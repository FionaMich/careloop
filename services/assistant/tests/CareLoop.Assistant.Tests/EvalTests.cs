using System.Text.Json;
using System.Text.RegularExpressions;
using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Tests;

/// <summary>
/// `make eval`: runs evals/assistant/golden.jsonl through the engine with the scripted model and prints one row per
/// item. Thresholds come from evals/thresholds.yaml. The same golden set becomes a LangSmith dataset in section 11.
/// </summary>
[Trait("Category", "Eval")]
public sealed partial class EvalTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record GoldenItem(string Id, string Question, string Persona, string ExpectedOutcome, string[] ExpectedSources, string[] MustNotContain);

    [Fact]
    public async Task Golden_set_meets_the_thresholds()
    {
        var root = RepositoryRoot();
        var items = File.ReadLines(Path.Combine(root, "evals", "assistant", "golden.jsonl")).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<GoldenItem>(l, Json)!).ToList();
        var thresholds = Thresholds(File.ReadAllText(Path.Combine(root, "evals", "thresholds.yaml")));
        Assert.Equal(20, items.Count);

        var engine = Corpus.Engine(new ScriptedModelGateway());
        var outcomeHits = 0;
        var sourceHits = 0;
        var cleanHits = 0;
        output.WriteLine("| id | persona | expected | actual | sources | clean |");
        output.WriteLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var item in items)
        {
            var turn = await engine.AnswerAsync(item.Question, Persona(item.Persona), TestContext.Current.CancellationToken);
            var outcomeOk = string.Equals(turn.Outcome.ToString(), item.ExpectedOutcome, StringComparison.OrdinalIgnoreCase);
            var sourcesOk = item.ExpectedSources.All(s => turn.Sources.Any(t => t.StartsWith(s, StringComparison.OrdinalIgnoreCase)));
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

    private static PatientContext Persona(string name) => name switch
    {
        "ruth" => Corpus.Ruth,
        "canary" => Corpus.Canary,
        "amina" => new(["Amina Hassan", "Hassan", "SYN-0003"], ["Diabetes"], [new("Metformin", "500 mg", "at 08:00, 20:00", false)], [new("Glucose", "5.8 mmol/L", new DateOnly(2026, 12, 8)), new("Glucose", "3.2 mmol/L", new DateOnly(2026, 12, 2))], [], []),
        "daniel" => new(["Daniel Okafor", "Okafor", "SYN-0002"], ["Hypertension"], [new("Amlodipine", "5 mg", "at 08:00", false)], [new("BloodPressure", "148/94 mmHg", new DateOnly(2026, 12, 7))], [new("BloodPressure", "Raised", new DateOnly(2026, 12, 7))], [new("Open", "Medium", new DateOnly(2026, 12, 7))]),
        _ => PatientContext.Empty,
    };

    // shortcut: thresholds.yaml is flat `key: number` lines; a YAML library arrives with the section 11 eval suite.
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

    [GeneratedRegex("^\\s*([a-z_]+):\\s*([0-9.]+)\\s*(?:#.*)?$", RegexOptions.Multiline)]
    private static partial Regex Line();
}
