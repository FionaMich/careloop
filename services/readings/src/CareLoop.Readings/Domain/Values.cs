namespace CareLoop.Readings.Domain;

public enum ReadingKind { BloodPressure, Glucose, Weight, HeartRate }

public enum ReadingSource { Home, Device }

// Same members in the same order as care-record's enums: PatientEnrolled.v1 arrives with enums written as numbers.
public enum Programme { Hypertension, Diabetes, HeartFailure }

public enum Tier { Low, Medium, High }

/// <summary>One number a reading carries. A blood pressure reading carries two; every other kind carries one.</summary>
public enum Metric { Systolic, Diastolic, Glucose, Weight, HeartRate }

public readonly record struct Observation(Metric Metric, decimal Value);

public sealed record MetricSpec(Metric Metric, ReadingKind Kind, string Unit, decimal Min, decimal Max)
{
    public string Rule => $"{Metric.ToString().ToLowerInvariant()}-plausible-range";

    public bool IsPlausible(decimal value) => value >= Min && value <= Max;
}

/// <summary>Physiological bounds: a value outside them is a device or typing error, never a clinical finding.</summary>
public static class PlausibilityRules
{
    public static readonly IReadOnlyDictionary<Metric, MetricSpec> ByMetric = new MetricSpec[]
    {
        new(Metric.Systolic, ReadingKind.BloodPressure, "mmHg", 60, 260),
        new(Metric.Diastolic, ReadingKind.BloodPressure, "mmHg", 30, 160),
        new(Metric.Glucose, ReadingKind.Glucose, "mmol/L", 1, 40),
        new(Metric.Weight, ReadingKind.Weight, "kg", 20, 300),
        new(Metric.HeartRate, ReadingKind.HeartRate, "bpm", 25, 250),
    }.ToDictionary(s => s.Metric);

    public static string UnitOf(ReadingKind kind) => ByMetric.Values.First(s => s.Kind == kind).Unit;

    public static MetricSpec? FirstViolation(IEnumerable<Observation> observations) =>
        observations.Select(o => (Spec: ByMetric[o.Metric], o.Value)).FirstOrDefault(x => !x.Spec.IsPlausible(x.Value)).Spec;
}

/// <summary>The numbers of one reading, shaped by its kind: two for blood pressure, one otherwise.</summary>
public sealed record Measurement
{
    private Measurement(ReadingKind kind, IReadOnlyList<Observation> observations)
    {
        Kind = kind;
        Observations = observations;
    }

    public ReadingKind Kind { get; }

    public IReadOnlyList<Observation> Observations { get; }

    public static Measurement BloodPressure(int systolic, int diastolic) =>
        new(ReadingKind.BloodPressure, [new(Metric.Systolic, systolic), new(Metric.Diastolic, diastolic)]);

    public static Measurement Single(ReadingKind kind, decimal value) => kind switch
    {
        ReadingKind.Glucose => new(kind, [new(Metric.Glucose, value)]),
        ReadingKind.Weight => new(kind, [new(Metric.Weight, value)]),
        ReadingKind.HeartRate => new(kind, [new(Metric.HeartRate, value)]),
        _ => throw new ArgumentException("Blood pressure has a systolic and a diastolic value.", nameof(kind)),
    };

    /// <summary>Parses the request's nullable fields; the error names what is missing or not allowed for the kind.</summary>
    public static bool TryCreate(ReadingKind kind, int? systolic, int? diastolic, decimal? value, out Measurement? measurement, out string? error)
    {
        (measurement, error) = (kind, systolic, diastolic, value) switch
        {
            (ReadingKind.BloodPressure, { } s, { } d, null) => (BloodPressure(s, d), null),
            (ReadingKind.BloodPressure, _, _, _) => ((Measurement?)null, "Blood pressure needs systolic and diastolic and no value."),
            (_, null, null, { } v) => (Single(kind, v), null),
            _ => (null, $"{kind} needs a value and no systolic or diastolic."),
        };
        return measurement is not null;
    }
}
