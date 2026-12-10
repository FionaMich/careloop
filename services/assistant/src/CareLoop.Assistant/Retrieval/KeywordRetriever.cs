using System.Text.RegularExpressions;
using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// BM25-lite over the corpus chunks: every <c>## </c> section of every <c>corpus/*.md</c> file is one self-contained
/// unit tagged <c>[corpus: file-stem]</c>. In memory, deterministic, no network. Ties break on file then section order.
/// </summary>
public sealed partial class KeywordRetriever : ISearchStage
{
    private const double K1 = 1.2;
    private const double B = 0.75;

    private static readonly HashSet<string> StopWords = new(
        ["the", "and", "for", "you", "your", "with", "that", "this", "are", "how", "what", "when", "can", "should", "does", "not", "have", "has", "from", "into", "than", "then", "them", "they", "will", "about", "which", "each", "any", "all", "its", "our", "out", "who", "why", "was", "were", "been", "being", "did"],
        StringComparer.OrdinalIgnoreCase);

    private readonly List<Chunk> chunks;
    private readonly Dictionary<string, int> documentFrequency = new(StringComparer.OrdinalIgnoreCase);
    private readonly double averageLength;

    public KeywordRetriever(IEnumerable<CorpusDocument> documents)
    {
        chunks = documents.SelectMany(d => d.Sections.Select(text => Chunk.Of(d.Slug, text))).ToList();
        foreach (var term in chunks.SelectMany(c => c.Terms.Keys))
        {
            documentFrequency[term] = documentFrequency.GetValueOrDefault(term) + 1;
        }

        averageLength = chunks.Count == 0 ? 1 : chunks.Average(c => c.Length);
    }

    public string Name => Stages.Keyword;

    public int ChunkCount => chunks.Count;

    /// <summary>Every chunk as the source it is cited by, in corpus order; the vector stage embeds these.</summary>
    public IReadOnlyList<Source> Chunks => chunks.Select(c => c.Source).ToList();

    public static KeywordRetriever FromDirectory(string path) => new(CorpusDocument.FromDirectory(path));

    public Task<IReadOnlyList<Hit>> SearchAsync(string question, PatientContext patient, int limit, CancellationToken ct) => Task.FromResult(Search(question, limit));

    public IReadOnlyList<Hit> Search(string question, int limit)
    {
        var query = Tokenise(question).Distinct().ToList();
        return chunks
            .Select((chunk, order) => (chunk, order, score: query.Sum(term => Score(chunk, term))))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score).ThenBy(x => x.order)
            .Take(limit)
            .Select(x => new Hit(x.chunk.Source, Stages.Keyword, x.score))
            .ToList();
    }

    private double Score(Chunk chunk, string term)
    {
        if (!chunk.Terms.TryGetValue(term, out var tf))
        {
            return 0;
        }

        var idf = Math.Log(1 + ((chunks.Count - documentFrequency[term] + 0.5) / (documentFrequency[term] + 0.5)));
        return idf * (tf * (K1 + 1)) / (tf + (K1 * (1 - B + (B * chunk.Length / averageLength))));
    }

    /// <summary>Lower-cased, stop-word-free, stemmed tokens; the test fake judges relevance with the same tokens.</summary>
    public static IEnumerable<string> Tokenise(string text) =>
        Token().Matches(text.ToLowerInvariant()).Select(m => m.Value).Where(t => t.Length > 2 && !StopWords.Contains(t)).Select(Stem);

    // shortcut: a three-suffix stemmer, enough for a six-document corpus; swap for a real analyser when the corpus grows.
    private static string Stem(string token) => token switch
    {
        _ when token.EndsWith("ing", StringComparison.Ordinal) && token.Length > 5 => token[..^3],
        _ when token.EndsWith("es", StringComparison.Ordinal) && token.Length > 4 => token[..^2],
        _ when token.EndsWith('s') && token.Length > 3 => token[..^1],
        _ => token,
    };

    private sealed record Chunk(Source Source, Dictionary<string, int> Terms, int Length)
    {
        public static Chunk Of(string slug, string text)
        {
            var terms = Tokenise(text).GroupBy(t => t, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            return new(new Source($"corpus: {slug}", text), terms, terms.Values.Sum());
        }
    }

    [GeneratedRegex("[a-z][a-z0-9'-]*")]
    private static partial Regex Token();
}
