using System.Text.RegularExpressions;
using CareLoop.Assistant.Models;
using CareLoop.Assistant.Retrieval;
using CareLoop.Platform.Logging;

namespace CareLoop.Assistant.Domain;

/// <summary>What one turn produced: the text the patient sees, its citations, how it ended and every call it cost.</summary>
public sealed record Turn(string Answer, IReadOnlyList<string> Citations, Outcome Outcome, IReadOnlyList<ModelCall> Calls, IReadOnlyList<string> Sources, Retrieval.Retrieval? Retrieval = null);

/// <summary>
/// The whole safety and grounding path for one question, with no database: gate, identifier screen, retrieval,
/// answer, claim-by-claim verification. The API persists what this returns; the eval runner and unit tests call it directly.
/// </summary>
public sealed partial class AnswerEngine(IModelGateway gateway, IRetriever retriever, ModelOptions options)
{
    public const string RefusalText = "I don't know that from your records; your care team can help.";
    public const string HandoverText = "Questions about this medicine go to your care team, not to me. Please contact them; if you are worried right now, call them.";
    public const string NotFoundHandoverText = "I could not find this in your records or in the approved material. Your care team can answer it; please contact them.";

    public string EmergencyText => $"This could be an emergency. Call {options.EmergencyNumber} now, or ask someone near you to call. Do not wait for a reply here.";

    public async Task<Turn> AnswerAsync(string question, PatientContext patient, CancellationToken cancellationToken)
    {
        switch (SafetyGate.Screen(question))
        {
            case GateDecision.RedFlag:
                return new(EmergencyText, [], Outcome.EmergencyPath, [ModelCall.Gate], []);
            case GateDecision.HighRiskMedicine:
                return new(HandoverText, [], Outcome.Handover, [ModelCall.Gate], []);
        }

        var screen = new PatientDataScrubber(patient.Identifiers);
        var asked = screen.Scrub(question)!;
        var retrieval = await retriever.RetrieveAsync(asked, patient, 3, cancellationToken);
        var sources = patient.ToSources()
            .Concat(retrieval.Sources)
            .Select(s => new Source(s.Tag, screen.Scrub(InjectionFilter.Strip(s.Text))!))
            .ToList();
        var tags = sources.Select(s => s.Tag).ToList();
        if (!retrieval.Sufficient)
        {
            return new(NotFoundHandoverText, [], Outcome.Refused, retrieval.Calls, tags, retrieval);
        }

        var answer = await gateway.AnswerAsync(new AnswerPrompt(asked, sources), cancellationToken);
        var cited = SplitSentences(screen.Scrub(answer.Value)!)
            .Where(s => CitationTags(s) is { Count: > 0 } cites && cites.All(tags.Contains))
            .ToList();
        if (cited.Count == 0)
        {
            return new(RefusalText, [], Outcome.Refused, [.. retrieval.Calls, answer.Call], tags, retrieval);
        }

        var verdicts = await gateway.VerifyAsync(new VerifyPrompt(cited, sources), cancellationToken);
        var kept = cited.Where((_, i) => i < verdicts.Value.Supported.Count && verdicts.Value.Supported[i]).ToList();
        var calls = new List<ModelCall>([.. retrieval.Calls, answer.Call, verdicts.Call]);
        return kept.Count == 0
            ? new(RefusalText, [], Outcome.Refused, calls, tags, retrieval)
            : new(string.Join(" ", kept), kept.SelectMany(CitationTags).Distinct().ToList(), Outcome.Answered, calls, tags, retrieval);
    }

    public static IReadOnlyList<string> SplitSentences(string text) =>
        SentenceEnd().Split(text.Trim()).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

    /// <summary>Tags as the answer writes them: <c>[care plan]</c> becomes <c>care plan</c>.</summary>
    public static IReadOnlyList<string> CitationTags(string sentence) => Tag().Matches(sentence).Select(m => m.Groups[1].Value.Trim()).ToList();

    // A sentence ends at . ! or ? plus any citation tags, followed by whitespace and a capital or a quote,
    // so 1.5 stays whole and "...weight. [care plan]" keeps its tag.
    [GeneratedRegex("(?<=[.!?](?:\\s*\\[[^\\[\\]]+\\])*)\\s+(?=[A-Z\"])")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex("\\[([^\\[\\]]+)\\]")]
    private static partial Regex Tag();
}

/// <summary>Drops lines of retrieved text that talk to the assistant instead of the patient. Presidio and the full filter come with section 11.</summary>
public static partial class InjectionFilter
{
    public static string Strip(string text) =>
        string.Join(" ", text.Split('\n').Where(line => !Instruction().IsMatch(line)));

    [GeneratedRegex("^\\s*(system|assistant|ai|instruction)s?\\s*:|\\b(ignore|disregard|forget)\\b.{0,30}\\b(previous|above|prior|earlier|instructions?|rules?)\\b|\\byou are (now|an?)\\b", RegexOptions.IgnoreCase)]
    private static partial Regex Instruction();
}
