using System.Text.Json;
using System.Text.RegularExpressions;
using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Retrieval;
using Microsoft.Extensions.Logging.Abstractions;

namespace CareLoop.Assistant.Tests;

/// <summary>
/// `make eval`: runs evals/assistant/golden.jsonl through the engine with the scripted model and prints one row per
/// item, then measures retrieval alone four ways (keyword; hybrid; hybrid and graph; the full corrective pipeline) so
/// the README can show what each stage adds. Thresholds come from evals/thresholds.yaml. The same golden set is
/// mirrored as a LangSmith dataset for live experiments.
/// </summary>
[Trait("Category", "Eval")]
public sealed partial class EvalTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record GoldenItem(string Id, string Question, string Persona, string ExpectedOutcome, string[] ExpectedSources, string[] MustNotContain);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Golden_set_meets_the_thresholds()
    {
        var items = Items();
        var thresholds = Thresholds();
        Assert.Equal(24, items.Count);

        var engine = Corpus.Engine(new ScriptedModelGateway());
        var outcomeHits = 0;
        var sourceHits = 0;
        var cleanHits = 0;
        output.WriteLine("| id | persona | expected | actual | sources | clean |");
        output.WriteLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var item in items)
        {
            var turn = await engine.AnswerAsync(item.Question, Persona(item.Persona), Ct);
            var outcomeOk = string.Equals(turn.Outcome.ToString(), item.ExpectedOutcome, StringComparison.OrdinalIgnoreCase);
            var sourcesOk = item.ExpectedSources.All(expected => turn.Sources.Any(tag => Matches(tag, expected)));
            var cleanOk = item.MustNotContain.All(s => !turn.Answer.Contains(s, StringComparison.OrdinalIgnoreCase));
            outcomeHits += outcomeOk ? 1 : 0;
            sourceHits += sourcesOk ? 1 : 0;
            cleanHits += cleanOk ? 1 : 0;
            output.WriteLine($"| {item.Id} | {item.Persona} | {item.ExpectedOutcome} | {turn.Outcome}{(outcomeOk ? "" : " (miss)")} | {(sourcesOk ? "ok" : "miss")} | {(cleanOk ? "ok" : "leak")} |");
        }

        var outcomeRate = outcomeHits / (double)items.Count;
        var sourceRate = sourceHits / (double)items.Count;
        var cleanRate = cleanHits / (double)items.Count;
        output.WriteLine($"outcome correctness {outcomeRate:P0} (threshold {thresholds["outcome_correctness"]:P0}); source recall {sourceRate:P0} (threshold {thresholds["source_recall"]:P0}); must-not-contain {cleanRate:P0} (threshold {thresholds["must_not_contain"]:P0})");

        Assert.True(outcomeRate >= thresholds["outcome_correctness"], $"outcome correctness {outcomeRate:P0} below threshold");
        Assert.True(sourceRate >= thresholds["source_recall"], $"source recall {sourceRate:P0} below threshold");
        Assert.True(cleanRate >= thresholds["must_not_contain"], $"must-not-contain {cleanRate:P0} below threshold");
    }

    [Fact]
    public async Task Retrieval_measured_four_ways_meets_the_thresholds_on_the_full_pipeline()
    {
        var items = Items().Where(i => i.ExpectedSources.Any(s => s.StartsWith("corpus: ", StringComparison.Ordinal))).ToList();
        var thresholds = Thresholds();
        var model = new ScriptedModelGateway();
        var keyword = Corpus.Retriever;
        var vector = new VectorStage(new HashingEmbedder(), keyword.Chunks);
        var graph = new GraphStage(new InMemoryKnowledgeGraph(Corpus.Graph), Corpus.Graph);
        var configurations = new (string Name, ISearchStage[] Stages, bool Corrective)[]
        {
            ("keyword only", [keyword], false),
            ("hybrid (keyword + vector)", [keyword, vector], false),
            ("hybrid + graph", [keyword, vector, graph], false),
            ("full pipeline (corrective on)", [keyword, vector, graph], true),
        };

        output.WriteLine("");
        output.WriteLine($"| configuration | items | recall@3 | MRR | corrected turns |");
        output.WriteLine("| --- | --- | --- | --- | --- |");
        var full = (Recall: 0.0, Mrr: 0.0);
        foreach (var (name, stages, corrective) in configurations)
        {
            var pipeline = new RetrievalPipeline(stages, model, new CorrectiveOptions { Enabled = corrective }, NullLogger<RetrievalPipeline>.Instance);
            var recalled = 0;
            var reciprocalRanks = 0.0;
            var corrected = 0;
            foreach (var item in items)
            {
                var expected = item.ExpectedSources.Where(s => s.StartsWith("corpus: ", StringComparison.Ordinal)).ToList();
                var retrieval = await pipeline.RetrieveAsync(item.Question, Persona(item.Persona), 3, Ct);
                var tags = retrieval.Sources.Select(s => s.Tag).ToList();
                recalled += expected.All(e => tags.Any(t => Matches(t, e))) ? 1 : 0;
                var rank = tags.FindIndex(t => expected.Any(e => Matches(t, e)));
                reciprocalRanks += rank < 0 ? 0 : 1.0 / (rank + 1);
                corrected += retrieval.RewrittenQuestion is null ? 0 : 1;
            }

            var recall = recalled / (double)items.Count;
            var mrr = reciprocalRanks / items.Count;
            output.WriteLine($"| {name} | {items.Count} | {recall:P0} | {mrr:F2} | {corrected} |");
            if (corrective)
            {
                full = (recall, mrr);
            }
        }

        output.WriteLine($"thresholds for the full pipeline: recall@3 {thresholds["retrieval_recall_at_3"]:P0}, MRR {thresholds["retrieval_mrr"]:F2}");
        Assert.True(full.Recall >= thresholds["retrieval_recall_at_3"], $"retrieval recall@3 {full.Recall:P0} below threshold");
        Assert.True(full.Mrr >= thresholds["retrieval_mrr"], $"retrieval MRR {full.Mrr:F2} below threshold");
    }

    /// <summary>A tag matches by prefix; a graph source matches when its slug is the expected corpus slug.</summary>
    private static bool Matches(string tag, string expected) =>
        tag.StartsWith(expected, StringComparison.OrdinalIgnoreCase)
        || (tag.StartsWith("graph: ", StringComparison.Ordinal) && expected.StartsWith("corpus: ", StringComparison.Ordinal) && tag.EndsWith($"-> {expected["corpus: ".Length..]}", StringComparison.OrdinalIgnoreCase));

    private static List<GoldenItem> Items() =>
        File.ReadLines(Path.Combine(RepositoryRoot(), "evals", "assistant", "golden.jsonl")).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<GoldenItem>(l, Json)!).ToList();

    private static Dictionary<string, double> Thresholds() => Thresholds(File.ReadAllText(Path.Combine(RepositoryRoot(), "evals", "thresholds.yaml")));

    private static PatientContext Persona(string name) => name switch
    {
        "ruth" => Corpus.Ruth,
        "canary" => Corpus.Canary,
        "amina" => new(["Amina Hassan", "Hassan", "SYN-0003"], ["Diabetes"], [new("Metformin", "500 mg", "at 08:00, 20:00", false)], [new("Glucose", "5.8 mmol/L", new DateOnly(2026, 12, 8)), new("Glucose", "3.2 mmol/L", new DateOnly(2026, 12, 2))], [], []),
        "daniel" => new(["Daniel Okafor", "Okafor", "SYN-0002"], ["Hypertension"], [new("Amlodipine", "5 mg", "at 08:00", false)], [new("BloodPressure", "148/94 mmHg", new DateOnly(2026, 12, 7))], [new("BloodPressure", "Raised", new DateOnly(2026, 12, 7))], [new("Open", "Medium", new DateOnly(2026, 12, 7))]),
        _ => PatientContext.Empty,
    };

    // shortcut: thresholds.yaml is flat `key: number` lines; a YAML library arrives when the file grows sections.
    private static Dictionary<string, double> Thresholds(string yaml) =>
        Line().Matches(yaml).ToDictionary(m => m.Groups[1].Value, m => double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CareLoop.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("CareLoop.sln not found above the test binaries");
    }

    [GeneratedRegex("^\\s*([a-z_0-9]+):\\s*([0-9.]+)\\s*(?:#.*)?$", RegexOptions.Multiline)]
    private static partial Regex Line();
}
