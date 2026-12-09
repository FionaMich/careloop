using System.Globalization;
using System.Text.RegularExpressions;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace CareLoop.Platform.Logging;

/// <summary>
/// Last line of defence: replaces known canary values in every log record before any exporter sees it.
/// The policy is identifiers only in logs; this processor proves the policy holds and blunts a slip.
/// </summary>
public sealed class PatientDataScrubber : BaseProcessor<LogRecord>
{
    public const string Redacted = "[redacted]";

    private readonly Regex? pattern;

    public PatientDataScrubber(IEnumerable<string> values)
    {
        var distinct = values
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(v => v.Length)
            .Select(Regex.Escape)
            .ToArray();
        pattern = distinct.Length == 0
            ? null
            : new Regex(string.Join('|', distinct), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    public static IReadOnlyList<string> ParseList(string? commaSeparated) =>
        string.IsNullOrWhiteSpace(commaSeparated)
            ? []
            : commaSeparated.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string? Scrub(string? text) => text is null || pattern is null ? text : pattern.Replace(text, Redacted);

    // shortcut: log scopes are read-only on LogRecord, so a canary placed in a scope is not scrubbed; scopes carry
    // patient_id only by convention (PatientLogScope). Upgrade by exporting scopes through a wrapping exporter.
    public override void OnEnd(LogRecord data)
    {
        if (pattern is null)
        {
            return;
        }

        data.FormattedMessage = Scrub(data.FormattedMessage);
        data.Body = Scrub(data.Body);

        if (data.Attributes is { Count: > 0 } attributes)
        {
            data.Attributes = attributes.Select(ScrubAttribute).ToList();
        }

        if (data.Exception is { } exception && Scrub(exception.ToString()) is { } scrubbed && scrubbed != exception.ToString())
        {
            data.Exception = new RedactedException(exception.GetType().FullName, scrubbed);
        }
    }

    private KeyValuePair<string, object?> ScrubAttribute(KeyValuePair<string, object?> attribute)
    {
        var text = Convert.ToString(attribute.Value, CultureInfo.InvariantCulture);
        var scrubbed = Scrub(text);
        return scrubbed == text ? attribute : new(attribute.Key, scrubbed);
    }

    private sealed class RedactedException(string? originalType, string scrubbed)
        : Exception($"{originalType}: {scrubbed}");
}
