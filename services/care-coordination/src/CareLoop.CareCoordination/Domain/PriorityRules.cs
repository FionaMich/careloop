namespace CareLoop.CareCoordination.Domain;

/// <summary>The one place a (tier, alert kind) pair becomes a priority. Clinicians review this table, not code paths.</summary>
public static class PriorityRules
{
    private static readonly Dictionary<(CareTier, string), Priority> Rules = new()
    {
        [(CareTier.High, "BloodPressure")] = Priority.Urgent,
        [(CareTier.High, "Weight")] = Priority.Urgent,
        [(CareTier.High, "Glucose")] = Priority.High,
        [(CareTier.High, "HeartRate")] = Priority.High,
        [(CareTier.Medium, "BloodPressure")] = Priority.High,
        [(CareTier.Medium, "Weight")] = Priority.High,
        [(CareTier.Medium, "Glucose")] = Priority.Medium,
        [(CareTier.Medium, "HeartRate")] = Priority.Medium,
        [(CareTier.Low, "BloodPressure")] = Priority.Medium,
        [(CareTier.Low, "Weight")] = Priority.Medium,
        [(CareTier.Low, "Glucose")] = Priority.Low,
        [(CareTier.Low, "HeartRate")] = Priority.Low,
    };

    public static IReadOnlyList<string> KnownKinds { get; } = ["BloodPressure", "Weight", "Glucose", "HeartRate"];

    public static bool Has(CareTier tier, string kind) => Rules.ContainsKey((tier, kind));

    /// <summary>An alert kind the table does not name still lands on the worklist, at the tier's default priority.</summary>
    public static Priority For(CareTier tier, string? kind) =>
        kind is not null && Rules.TryGetValue((tier, kind), out var priority)
            ? priority
            : tier switch { CareTier.High => Priority.High, CareTier.Medium => Priority.Medium, _ => Priority.Low };
}
