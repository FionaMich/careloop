using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Infrastructure;
using CareLoop.Assistant.Models;
using CareLoop.Assistant.Retrieval;
using Microsoft.Extensions.Logging.Abstractions;

namespace CareLoop.Assistant.Tests;

/// <summary>
/// The scripted model. Answer: the first sentence of each source that shares a word with the question, each tagged, plus any
/// <see cref="ExtraSentences"/> a test injects. Verify: a sentence is supported when most of its words appear in a
/// source, so an invented sentence is rejected the way the real verifier would. Deterministic, no network.
/// </summary>
public sealed partial class ScriptedModelGateway : IModelGateway
{
    public const string Model = "scripted-fake";

    public ConcurrentQueue<AnswerPrompt> AnswerPrompts { get; } = new();

    public ConcurrentQueue<VerifyPrompt> VerifyPrompts { get; } = new();

    public ConcurrentQueue<GradePrompt> GradePrompts { get; } = new();

    public ConcurrentQueue<RewritePrompt> RewritePrompts { get; } = new();

    public int Calls => AnswerPrompts.Count + VerifyPrompts.Count + GradePrompts.Count + RewritePrompts.Count;

    /// <summary>Sentences the fake appends to every answer, for example an uncited claim or an invented fact.</summary>
    public List<string> ExtraSentences { get; } = [];

    /// <summary>When not empty, grades come from here in order instead of from word overlap, so a test can force a rewrite.</summary>
    public Queue<bool> ScriptedGrades { get; } = new();

    /// <summary>When set, every call throws, as a provider outage would.</summary>
    public bool Down { get; set; }

    public bool IsConfigured => true;

    /// <summary>Sufficient when any source's text or tag shares a stemmed word with the question; otherwise the first question word is missing.</summary>
    public Task<ModelReply<Grade>> GradeAsync(GradePrompt prompt, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        GradePrompts.Enqueue(prompt);
        var asked = KeywordRetriever.Tokenise(prompt.Question).ToList();
        var sufficient = ScriptedGrades.TryDequeue(out var scripted) ? scripted : prompt.Sources.Any(s => Shares(s, asked));
        return Task.FromResult(new ModelReply<Grade>(new Grade(sufficient, sufficient ? null : asked.FirstOrDefault()), Call(CallRole.Grade, prompt.Question.Length, 12)));
    }

    /// <summary>The question with its stop words removed and "guidance" appended: deterministic, and never longer than the original.</summary>
    public Task<ModelReply<string>> RewriteAsync(RewritePrompt prompt, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        RewritePrompts.Enqueue(prompt);
        var rewritten = string.Join(" ", KeywordRetriever.Tokenise(prompt.Question).Append("guidance"));
        return Task.FromResult(new ModelReply<string>(rewritten, Call(CallRole.Rewrite, prompt.Question.Length, rewritten.Length)));
    }

    public Task<ModelReply<string>> AnswerAsync(AnswerPrompt prompt, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        AnswerPrompts.Enqueue(prompt);
        // Only sources that share a stemmed word with the question, so an off-topic question gets no grounded sentence.
        var asked = KeywordRetriever.Tokenise(prompt.Question).ToList();
        var relevant = prompt.Sources.Where(s => Shares(s, asked));
        var sentences = relevant.Select(s => $"{FirstSentence(s.Text)} [{s.Tag}]").Concat(ExtraSentences);
        var text = string.Join(" ", sentences);
        return Task.FromResult(new ModelReply<string>(text.Length == 0 ? "I cannot answer that from your records." : text, Call(CallRole.Answer, prompt.Question.Length + prompt.Sources.Sum(s => s.Text.Length), text.Length)));
    }

    public Task<ModelReply<Verdicts>> VerifyAsync(VerifyPrompt prompt, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        VerifyPrompts.Enqueue(prompt);
        var corpus = new HashSet<string>(prompt.Sources.SelectMany(s => Words(s.Text)), StringComparer.OrdinalIgnoreCase);
        var verdicts = prompt.Sentences.Select(sentence =>
        {
            var words = Words(Tag().Replace(sentence, "")).ToList();
            return words.Count > 0 && words.Count(corpus.Contains) >= words.Count * 0.8;
        }).ToList();
        return Task.FromResult(new ModelReply<Verdicts>(new Verdicts(verdicts), Call(CallRole.Verify, prompt.Sentences.Sum(s => s.Length), prompt.Sentences.Count * 6)));
    }

    private void ThrowIfDown()
    {
        if (Down)
        {
            throw new ModelUnavailableException("scripted outage");
        }
    }

    private static ModelCall Call(CallRole role, int input, int output) => new(role, Model, "fake", "us", input / 4, output / 4, 1);

    // The tag counts too, so a graph source such as [graph: Furosemide -> daily-weight] is relevant to a question naming the medicine.
    private static bool Shares(Source source, IReadOnlyList<string> asked) => KeywordRetriever.Tokenise($"{source.Tag} {source.Text}").Any(asked.Contains);

    private static string FirstSentence(string text) => AnswerEngine.SplitSentences(text)[0];

    private static IEnumerable<string> Words(string text) => Word().Matches(text).Select(m => m.Value).Where(w => w.Length > 3);

    [GeneratedRegex("\\[[^\\]]*\\]")]
    private static partial Regex Tag();

    [GeneratedRegex("[A-Za-z0-9']+")]
    private static partial Regex Word();
}

/// <summary>
/// A deterministic stand-in for EmbeddingGemma: each stemmed token is hashed (FNV-1a, so the value is the same in every
/// process) into one of 64 dimensions and the vector is l2-normalised, so cosine similarity is word overlap.
/// </summary>
public sealed class HashingEmbedder : IEmbedder
{
    public string Model => "hashing-fake";

    public int Dimension => 64;

    public bool IsConfigured => true;

    public int Calls { get; private set; }

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Embed).ToList());
    }

    public float[] Embed(string text)
    {
        var vector = new float[Dimension];
        foreach (var token in KeywordRetriever.Tokenise(text))
        {
            vector[(int)(Fnv1a(token) % (uint)Dimension)] += 1;
        }

        var length = MathF.Sqrt(vector.Sum(v => v * v));
        return length == 0 ? vector : vector.Select(v => v / length).ToArray();
    }

    private static uint Fnv1a(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return hash;
    }
}

/// <summary>
/// The same graph the loader puts in Neo4j, walked in memory: one- and two-hop paths from each anchor to a section,
/// ordered by hop count then slug, one path per section. The eval runs on this so it never needs Docker.
/// </summary>
public sealed class InMemoryKnowledgeGraph(GraphContent content) : IKnowledgeGraph
{
    /// <summary>When set, every expansion throws, as a graph store that is down would.</summary>
    public bool Down { get; set; }

    public bool IsConfigured => true;

    public Task<IReadOnlyList<GraphPath>> ExpandAsync(IReadOnlyList<string> anchors, int limit, CancellationToken ct)
    {
        if (Down)
        {
            throw new InvalidOperationException("graph down");
        }

        var sections = content.Sections.ToDictionary(s => s.Slug);
        var paths = new List<(int Hops, GraphPath Path)>();
        foreach (var anchor in anchors)
        {
            foreach (var first in content.Edges.Where(e => string.Equals(e.From, anchor, StringComparison.OrdinalIgnoreCase)))
            {
                if (first.ToLabel == GraphContent.Section)
                {
                    paths.Add((1, Path(first.From, first.Type, sections[first.To])));
                    continue;
                }

                foreach (var second in content.Edges.Where(e => e.FromLabel == first.ToLabel && e.From == first.To && e.ToLabel == GraphContent.Section))
                {
                    paths.Add((2, Path(first.From, $"{first.Type}->{second.Type}", sections[second.To])));
                }
            }
        }

        return Task.FromResult<IReadOnlyList<GraphPath>>(paths
            .OrderBy(p => p.Hops).ThenBy(p => p.Path.SectionSlug, StringComparer.Ordinal).ThenBy(p => p.Path.From, StringComparer.Ordinal)
            .DistinctBy(p => p.Path.SectionSlug)
            .Take(limit)
            .Select(p => p.Path)
            .ToList());
    }

    private static GraphPath Path(string from, string relationship, GraphSection s) => new(from, relationship, s.Slug, s.Title, s.Text);
}

/// <summary>Patient records by id, set by each test; unknown patients get an empty context, as a down upstream would.</summary>
public sealed class FakePatientContextSource : IPatientContextSource
{
    public ConcurrentDictionary<Guid, PatientContext> Patients { get; } = new();

    public Task<PatientContext> LoadAsync(Guid patientId, CancellationToken cancellationToken) =>
        Task.FromResult(Patients.GetValueOrDefault(patientId, PatientContext.Empty));
}

public static class Corpus
{
    /// <summary>The real corpus, copied beside the test binaries by the service project.</summary>
    public static IReadOnlyList<CorpusDocument> Documents { get; } = CorpusDocument.FromDirectory(Path.Combine(AppContext.BaseDirectory, "corpus"));

    public static KeywordRetriever Retriever { get; } = new(Documents);

    public static GraphContent Graph { get; } = GraphContent.From(Documents);

    public static readonly PatientContext Ruth = Smoke.Ruth;

    public static readonly PatientContext Canary = new(
        [$"{CareLoop.Platform.Logging.Canary.GivenName} {CareLoop.Platform.Logging.Canary.FamilyName}", CareLoop.Platform.Logging.Canary.FamilyName, CareLoop.Platform.Logging.Canary.Email, CareLoop.Platform.Logging.Canary.Mrn],
        ["Hypertension"],
        [new("Amlodipine", "5 mg", "at 08:00", false)],
        [new("BloodPressure", "128/82 mmHg", new DateOnly(2026, 12, 8))],
        [],
        []);

    /// <summary>The full pipeline on fakes: keyword, hashing vectors, the in-memory graph and correction through the given gateway.</summary>
    public static RetrievalPipeline Pipeline(IModelGateway gateway, bool corrective = true) =>
        new(
            [Retriever, new VectorStage(new HashingEmbedder(), Retriever.Chunks), new GraphStage(new InMemoryKnowledgeGraph(Graph), Graph)],
            gateway,
            new CorrectiveOptions { Enabled = corrective },
            NullLogger<RetrievalPipeline>.Instance);

    public static AnswerEngine Engine(IModelGateway gateway) => new(gateway, Pipeline(gateway), new ModelOptions { EmergencyNumber = "911" });
}
