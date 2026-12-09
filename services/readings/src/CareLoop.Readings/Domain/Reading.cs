namespace CareLoop.Readings.Domain;

/// <summary>
/// A home or device reading. RecordedAt is stored in UTC with the device's offset beside it, so a local time
/// inside a daylight-saving gap or overlap is still one exact instant and can be shown as the patient saw it.
/// </summary>
public sealed class Reading
{
    private Reading()
    {
    }

    public Guid Id { get; private set; }

    public Guid PatientId { get; private set; }

    public ReadingKind Kind { get; private set; }

    public int? Systolic { get; private set; }

    public int? Diastolic { get; private set; }

    public decimal? Value { get; private set; }

    public string Unit { get; private set; } = "";

    public DateTimeOffset RecordedAt { get; private set; }

    public int RecordedOffsetMinutes { get; private set; }

    public ReadingSource Source { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset LocalRecordedAt => RecordedAt.ToOffset(TimeSpan.FromMinutes(RecordedOffsetMinutes));

    public IReadOnlyList<Observation> Observations => Kind == ReadingKind.BloodPressure
        ? [new(Metric.Systolic, Systolic!.Value), new(Metric.Diastolic, Diastolic!.Value)]
        : [new(PlausibilityRules.ByMetric.Values.First(s => s.Kind == Kind).Metric, Value!.Value)];

    public static Reading Record(Guid id, Guid patientId, Measurement measurement, DateTimeOffset recordedAt, ReadingSource source, DateTimeOffset receivedAt)
    {
        var values = measurement.Observations.ToDictionary(o => o.Metric, o => o.Value);
        return new Reading
        {
            Id = id,
            PatientId = patientId,
            Kind = measurement.Kind,
            Systolic = values.TryGetValue(Metric.Systolic, out var s) ? (int)s : null,
            Diastolic = values.TryGetValue(Metric.Diastolic, out var d) ? (int)d : null,
            Value = measurement.Kind == ReadingKind.BloodPressure ? null : measurement.Observations[0].Value,
            Unit = PlausibilityRules.UnitOf(measurement.Kind),
            // Postgres keeps microseconds; trimming the extra ticks here keeps in-memory and stored times equal at window boundaries.
            RecordedAt = new DateTimeOffset(recordedAt.UtcTicks - recordedAt.UtcTicks % 10, TimeSpan.Zero),
            RecordedOffsetMinutes = (int)recordedAt.Offset.TotalMinutes,
            Source = source,
            ReceivedAt = receivedAt.ToUniversalTime(),
        };
    }
}
