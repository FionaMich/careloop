using CareLoop.Readings.Domain;

namespace CareLoop.Readings.Infrastructure;

/// <summary>Starting thresholds written by the first migration. Clinicians change them through PUT /v1/thresholds.</summary>
public static class ThresholdDefaults
{
    private static readonly DateTimeOffset Seeded = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

    public static readonly Threshold[] All =
    [
        Range("0193a000-0000-7000-8000-000000000001", Programme.Hypertension, Metric.Systolic, null, 140),
        Range("0193a000-0000-7000-8000-000000000002", Programme.Hypertension, Metric.Diastolic, null, 90),
        Range("0193a000-0000-7000-8000-000000000003", Programme.Diabetes, Metric.Glucose, 4, 11),
        Threshold.Define(Guid.Parse("0193a000-0000-7000-8000-000000000004"), Programme.HeartFailure, Metric.Weight, ThresholdRule.RiseWithinDays, null, 2, 3, 1, Seeded),
        Range("0193a000-0000-7000-8000-000000000005", Programme.HeartFailure, Metric.HeartRate, 50, 120),
    ];

    private static Threshold Range(string id, Programme programme, Metric metric, decimal? lower, decimal? upper) =>
        Threshold.Define(Guid.Parse(id), programme, metric, ThresholdRule.OutsideRange, lower, upper, null, 1, Seeded);
}
