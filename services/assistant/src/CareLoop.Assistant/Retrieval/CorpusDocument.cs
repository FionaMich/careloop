using System.Text.RegularExpressions;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// One <c>corpus/*.md</c> file: front matter between <c>---</c> lines names the programmes, medicines, reading kinds and
/// conditions the document is about (the knowledge graph's source of truth); the body is the approved text.
/// </summary>
public sealed partial record CorpusDocument(
    string Slug,
    string Title,
    string Body,
    IReadOnlyList<string> Programmes,
    IReadOnlyList<string> Medicines,
    IReadOnlyList<string> Readings,
    IReadOnlyList<string> Conditions)
{
    /// <summary>Every <c>## </c> section of the body, whitespace-normalised, one citable unit each.</summary>
    public IReadOnlyList<string> Sections { get; } = Section().Split(Body).Skip(1).Select(s => Whitespace().Replace(s, " ").Trim()).Where(s => s.Length > 0).ToList();

    public static IReadOnlyList<CorpusDocument> FromDirectory(string path) =>
        Directory.EnumerateFiles(path, "*.md").Order(StringComparer.Ordinal).Select(f => Parse(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))).ToList();

    public static CorpusDocument Parse(string slug, string markdown)
    {
        var lists = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        var body = markdown;
        if (FrontMatter().Match(markdown) is { Success: true } front)
        {
            body = markdown[front.Length..];
            foreach (var line in front.Groups[1].Value.Split('\n'))
            {
                if (line.Split(':', 2) is [var key, var value])
                {
                    lists[key.Trim()] = value.Split(',').Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
                }
            }
        }

        var title = Heading().Match(body) is { Success: true } h ? h.Groups[1].Value.Trim() : slug;
        return new(slug, title, body, lists.GetValueOrDefault("programmes", []), lists.GetValueOrDefault("medicines", []), lists.GetValueOrDefault("readings", []), lists.GetValueOrDefault("conditions", []));
    }

    [GeneratedRegex("\\A---\\r?\\n(.*?)\\r?\\n---\\r?\\n", RegexOptions.Singleline)]
    private static partial Regex FrontMatter();

    [GeneratedRegex("^# (.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("^## ", RegexOptions.Multiline)]
    private static partial Regex Section();

    [GeneratedRegex("\\s+")]
    private static partial Regex Whitespace();
}
