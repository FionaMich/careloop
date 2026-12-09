using System.Text.RegularExpressions;
using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// BM25-lite over the corpus chunks: every <c>## </c> section of every <c>corpus/*.md</c> file is one self-contained
/// unit tagged <c>[corpus: file-stem]</c>. In memory, deterministic, no network. Ties break on file then section order.
/// </summary>
public sealed partial class KeywordRetriever : IRetriever
{
    private const double K1 = 1.2;
    private const double B = 0.75;

    private static readonly HashSet<string> StopWords = new(
        ["the", "and", "for", "you", "your", "with", "that", "this", "are", "how", "what", "when", "can", "should", "does", "not", "have", "has", "from", "into", "than", "then", "them", "they", "will", "about", "which", "each", "any", "all", "its", "our", "out", "who", "why", "was", "were", "been", "being", "did"],
        StringComparer.OrdinalIgnoreCase);

    private readonly List<Chunk> chunks;
    private readonly Dictionary<string, int> documentFrequency = new(StringComparer.OrdinalIgnoreCase);
    private readonly double averageLength;

    public KeywordRetriever(IEnumerable<(string Slug, string Markdown)> documents)
    {
        chunks = documents.SelectMany(d => Split(d.Slug, d.Markdown)).ToList();
        foreach (var term in chunks.SelectMany(c => c.Terms.Keys))
        {
            documentFrequency[term] = documentFrequency.GetValueOrDefault(term) + 1;
        }

        averageLength = chunks.Count == 0 ? 1 : chunks.Average(c => c.Length);
    }

    public int ChunkCount => chunks.Count;

    public static KeywordRetriever FromDirectory(string path) =>
        new(Directory.EnumerateFiles(path, "*.md").Order(StringComparer.Ordinal).Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))));

    public IReadOnlyList<Source> Retrieve(string question, int limit = 3)
    {
        var query = Tokenise(question).Distinct().ToList();
        return chunks
            .Select((chunk, order) => (chunk, order, score: query.Sum(term => Score(chunk, term))))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score).ThenBy(x => x.order)
            .Take(limit)
            .Select(x => new Source($"corpus: {x.chunk.Slug}", x.chunk.Text))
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

    private static IEnumerable<Chunk> Split(string slug, string markdown)
    {
        foreach (var section in Section().Split(markdown).Skip(1))
        {
            var text = Whitespace().Replace(section, " ").Trim();
            if (text.Length == 0)
            {
                continue;
            }

            var terms = Tokenise(text).GroupBy(t => t, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            yield return new Chunk(slug, text, terms, terms.Values.Sum());
        }
    }

    /// <summary>Lower-cased, stop-word-free, stemmed tokens; the test fake judges relevance with the same tokens.</summary>
    public static IEnumerable<string> Tokenise(string text) =>
        Token().Matches(text.ToLowerInvariant()).Select(m => m.Value).Where(t => t.Length > 2 && !StopWords.Contains(t)).Select(Stem);

    // shortcut: a three-suffix stemmer, enough for a six-document corpus; the section 11 pipeline brings a real analyser.
    private static string Stem(string token) => token switch
    {
        _ when token.EndsWith("ing", StringComparison.Ordinal) && token.Length > 5 => token[..^3],
        _ when token.EndsWith("es", StringComparison.Ordinal) && token.Length > 4 => token[..^2],
        _ when token.EndsWith('s') && token.Length > 3 => token[..^1],
        _ => token,
    };

    private sealed record Chunk(string Slug, string Text, Dictionary<string, int> Terms, int Length);

    [GeneratedRegex("^## ", RegexOptions.Multiline)]
    private static partial Regex Section();

    [GeneratedRegex("[a-z][a-z0-9'-]*")]
    private static partial Regex Token();

    [GeneratedRegex("\\s+")]
    private static partial Regex Whitespace();
}
