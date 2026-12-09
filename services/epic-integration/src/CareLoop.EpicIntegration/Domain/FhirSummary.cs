namespace CareLoop.EpicIntegration.Domain;

// The read model CareLoop keeps of a patient's Epic chart: codes, statuses and measurements, no names or contact
// details. Stored as jsonb in epic_summaries and returned by GET .../epic/summary.

public sealed record CodedItem(string? System, string? Code, string? Display);

public sealed record ConditionSummary(string Id, CodedItem Code, string? ClinicalStatus, string? OnsetDate);

public sealed record MedicationSummary(string Id, CodedItem Medication, string? Status, string? AuthoredOn, string? Dosage);

/// <summary>The latest observation per LOINC code. Blood pressure carries its two components; the rest one value.</summary>
public sealed record VitalSign(string Loinc, string Name, decimal? Value, decimal? Systolic, decimal? Diastolic, string? Unit, string? EffectiveAt);

public sealed record AllergySummary(string Id, CodedItem Code, string? ClinicalStatus, string? Criticality);

public sealed record FhirSummary(
    IReadOnlyList<ConditionSummary> Conditions,
    IReadOnlyList<MedicationSummary> Medications,
    IReadOnlyList<VitalSign> Vitals,
    IReadOnlyList<AllergySummary> Allergies)
{
    /// <summary>The vital signs CareLoop tracks, by LOINC code. Blood pressure 85354-9 has components 8480-6 and 8462-4.</summary>
    public static readonly IReadOnlyDictionary<string, string> VitalCodes = new Dictionary<string, string>
    {
        ["85354-9"] = "BloodPressure",
        ["29463-7"] = "Weight",
        ["2339-0"] = "Glucose",
        ["8867-4"] = "HeartRate",
    };

    public const string SystolicCode = "8480-6";
    public const string DiastolicCode = "8462-4";
}

/// <summary>One stored sync of the summary, with the Epic Patient version it was read against.</summary>
public sealed class EpicSummary
{
    private EpicSummary()
    {
    }

    public Guid PatientId { get; private set; }

    public string EpicPatientId { get; private set; } = "";

    public string? EpicVersionId { get; private set; }

    public string Payload { get; private set; } = "";

    public int ConditionCount { get; private set; }

    public int MedicationCount { get; private set; }

    public int ObservationCount { get; private set; }

    public DateTimeOffset SyncedAt { get; private set; }

    public static EpicSummary Create(Guid patientId) => new() { PatientId = patientId };

    public void Store(string epicPatientId, string? versionId, string payload, int conditions, int medications, int observations, DateTimeOffset now) =>
        (EpicPatientId, EpicVersionId, Payload, ConditionCount, MedicationCount, ObservationCount, SyncedAt) =
        (epicPatientId, versionId, payload, conditions, medications, observations, now);
}
