using Hl7.Fhir.Model;

namespace CareLoop.EpicIntegration.Domain;

/// <summary>Answers "is this SNOMED CT concept a kind of that one?". <c>null</c> means the server could not answer.</summary>
public interface ITerminology
{
    Task<bool?> IsAAsync(string conceptId, string ancestorId, CancellationToken cancellationToken);
}

/// <summary>
/// One care-gap rule: a patient with an active condition under <see cref="ConditionConceptId"/> (or an ICD-10-CM code
/// starting with one of <see cref="Icd10Prefixes"/>) should have one of <see cref="Loinc"/> measured within
/// <see cref="MaxAgeDays"/>.
/// </summary>
public sealed record CareGapRule(
    string Id, string Programme, string ConditionConceptId, string[] Icd10Prefixes, string[] Loinc, int MaxAgeDays, string Measure, string Summary);

/// <summary>A rule the chart does not meet. <see cref="LastMeasuredAt"/> is null when the measurement was never recorded.</summary>
public sealed record CareGap(CareGapRule Rule, DateTimeOffset? LastMeasuredAt);

public sealed record CareGapResult(IReadOnlyList<CareGap> Gaps, bool TerminologyFellBack);

/// <summary>
/// The care-gap rules shown as CDS Hooks cards inside Epic. Rules decide every card; no model is involved. The windows
/// are the clinical lead's choice, changed only by a reviewed pull request (ADR 0012).
/// </summary>
public static class CareGaps
{
    public const string Snomed = "http://snomed.info/sct";
    public const string Icd10Cm = "http://hl7.org/fhir/sid/icd-10-cm";
    public const string Loinc = "http://loinc.org";

    /// <summary>A reading dated this far ahead of now is clock skew, further is a data error and does not count.</summary>
    private static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);

    public static readonly IReadOnlyList<CareGapRule> Rules =
    [
        new("htn-bp", "hypertension", "38341003", ["I10", "I11", "I12", "I13", "I15", "I16"], ["85354-9", "8480-6"], 90,
            "blood pressure", "Hypertension: no blood pressure recorded in the last 90 days"),
        new("dm-hba1c", "diabetes", "73211009", ["E10", "E11", "E13"], ["4548-4"], 180,
            "HbA1c", "Diabetes: no HbA1c recorded in the last 180 days"),
        new("hf-weight", "heart failure", "84114007", ["I50"], ["29463-7"], 30,
            "weight", "Heart failure: no weight recorded in the last 30 days"),
    ];

    /// <summary>Every LOINC code any rule reads, for the prefetch template and the fallback search.</summary>
    public static IEnumerable<string> AllLoinc => Rules.SelectMany(r => r.Loinc).Distinct();

    public static async Task<CareGapResult> FindAsync(
        Patient patient, IEnumerable<Condition> conditions, IEnumerable<Observation> observations, IReadOnlyList<CareGapRule> rules,
        ITerminology terminology, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (IsDeceased(patient))
        {
            return new CareGapResult([], false);
        }

        var subject = $"Patient/{patient.Id}";
        var active = conditions.Where(c => About(c.Subject, subject) && IsActive(c)).ToList();
        var measured = observations.Where(o => About(o.Subject, subject) && Counts(o, now)).ToList();
        var fellBack = false;
        var gaps = new List<CareGap>();

        foreach (var rule in rules)
        {
            var applies = false;
            foreach (var coding in active.SelectMany(c => c.Code?.Coding ?? []))
            {
                var (matches, unknown) = await MatchesAsync(coding, rule, terminology, cancellationToken);
                fellBack |= unknown;
                if (matches)
                {
                    applies = true;
                    break;
                }
            }

            if (!applies)
            {
                continue;
            }

            var last = measured
                .Where(o => o.Code?.Coding.Any(c => c.System == Loinc && rule.Loinc.Contains(c.Code)) == true)
                .Select(EffectiveAt)
                .Max();
            if (last is null || now - last.Value > TimeSpan.FromDays(rule.MaxAgeDays))
            {
                gaps.Add(new CareGap(rule, last));
            }
        }

        return new CareGapResult(gaps, fellBack);
    }

    private static async Task<(bool Matches, bool Unknown)> MatchesAsync(Coding coding, CareGapRule rule, ITerminology terminology, CancellationToken cancellationToken)
    {
        if (coding.System == Icd10Cm)
        {
            return (rule.Icd10Prefixes.Any(p => coding.Code?.StartsWith(p, StringComparison.OrdinalIgnoreCase) == true), false);
        }

        if (coding.System != Snomed || coding.Code is null)
        {
            return (false, false);
        }

        if (coding.Code == rule.ConditionConceptId)
        {
            return (true, false);
        }

        // Unknown counts as no match: a gap may be missed while Hermes is down, which the fallback flag makes visible.
        var isA = await terminology.IsAAsync(coding.Code, rule.ConditionConceptId, cancellationToken);
        return (isA == true, isA is null);
    }

    private static bool IsDeceased(Patient patient) => patient.Deceased switch
    {
        FhirBoolean b => b.Value == true,
        FhirDateTime => true,
        _ => false,
    };

    private static bool About(ResourceReference? reference, string subject) => reference?.Reference == subject;

    private static bool IsActive(Condition condition)
    {
        var clinical = condition.ClinicalStatus?.Coding.FirstOrDefault()?.Code;
        var verification = condition.VerificationStatus?.Coding.FirstOrDefault()?.Code;
        return clinical is "active" or "recurrence" or "relapse" && verification is not ("refuted" or "entered-in-error");
    }

    private static bool Counts(Observation observation, DateTimeOffset now) =>
        observation.Status is ObservationStatus.Final or ObservationStatus.Amended or ObservationStatus.Corrected
        && EffectiveAt(observation) is { } at && at <= now + FutureTolerance;

    private static DateTimeOffset? EffectiveAt(Observation observation) => observation.Effective switch
    {
        FhirDateTime d when d.TryToDateTimeOffset(out var at) => at,
        Period { StartElement: { } start } when start.TryToDateTimeOffset(out var at) => at,
        Instant { Value: { } at } => at,
        _ => null,
    };
}
