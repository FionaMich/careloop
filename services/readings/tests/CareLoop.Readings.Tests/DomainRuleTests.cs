using CareLoop.Platform;
using CareLoop.Readings.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace CareLoop.Readings.Tests;

/// <summary>Pure domain rules: no Docker, no database.</summary>
public sealed class DomainRuleTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);

    private static readonly Gen<(Metric Metric, decimal Value)> AnyObservation =
        from metric in Gen.Elements(Enum.GetValues<Metric>())
        from tenths in Gen.Choose(-500, 4000)
        select (metric, tenths / 10m);

    [Property(MaxTest = 1000)]
    public Property A_value_is_refused_exactly_when_it_lies_outside_its_metric_bounds_and_the_refusal_names_that_metric() =>
        Prop.ForAll(AnyObservation.ToArbitrary(), o =>
        {
            var spec = PlausibilityRules.ByMetric[o.Metric];
            var violation = PlausibilityRules.FirstViolation([new Observation(o.Metric, o.Value)]);
            var outside = o.Value < spec.Min || o.Value > spec.Max;
            return outside ? violation?.Rule == spec.Rule : violation is null;
        });

    [Theory]
    [InlineData(ReadingKind.BloodPressure, 120, 80, null, true)]
    [InlineData(ReadingKind.BloodPressure, 120, null, null, false)]
    [InlineData(ReadingKind.BloodPressure, 120, 80, 5.0, false)]
    [InlineData(ReadingKind.Glucose, null, null, 5.5, true)]
    [InlineData(ReadingKind.Glucose, 120, null, 5.5, false)]
    [InlineData(ReadingKind.Weight, null, null, null, false)]
    public void A_measurement_takes_the_shape_its_kind_needs(ReadingKind kind, int? systolic, int? diastolic, double? value, bool valid)
    {
        Assert.Equal(valid, Measurement.TryCreate(kind, systolic, diastolic, (decimal?)value, out _, out var error));
        Assert.Equal(valid, error is null);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public void EC_READ_002_a_reading_keeps_the_device_offset_and_stores_the_exact_instant()
    {
        var inDstGap = DateTimeOffset.Parse("2026-03-08T02:30:00-05:00");

        var reading = Reading.Record(Guid.NewGuid(), Guid.NewGuid(), Measurement.BloodPressure(120, 80), inDstGap, ReadingSource.Home, At);

        Assert.Equal(TimeSpan.Zero, reading.RecordedAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero), reading.RecordedAt);
        Assert.Equal(inDstGap, reading.LocalRecordedAt);
        Assert.Equal(TimeSpan.FromHours(-5), reading.LocalRecordedAt.Offset);
    }

    private static Alert NewAlert()
    {
        var reading = Reading.Record(Guid.NewGuid(), Guid.NewGuid(), Measurement.BloodPressure(150, 95), At, ReadingSource.Home, At);
        var threshold = Threshold.Define(Guid.NewGuid(), Programme.Hypertension, Metric.Systolic, ThresholdRule.OutsideRange, null, 140, null, 1, At);
        return Alert.Raise(Guid.NewGuid(), reading, threshold, 150, Tier.Medium, At);
    }

    [Fact]
    public void An_alert_moves_raised_to_acknowledged_to_closed_and_repeats_change_nothing()
    {
        var alert = NewAlert();

        Assert.True(alert.Apply(AlertAction.Acknowledge, At.AddMinutes(1)));
        Assert.False(alert.Apply(AlertAction.Acknowledge, At.AddMinutes(2)));
        Assert.True(alert.Apply(AlertAction.Close, At.AddMinutes(3)));
        Assert.False(alert.Apply(AlertAction.Close, At.AddMinutes(4)));

        Assert.Equal(AlertStatus.Closed, alert.Status);
        Assert.Equal(At.AddMinutes(1), alert.AcknowledgedAt);
        Assert.Equal(At.AddMinutes(3), alert.ClosedAt);
        Assert.Single(alert.Readings);
    }

    [Fact]
    public void A_closed_alert_refuses_to_be_acknowledged()
    {
        var alert = NewAlert();
        alert.Apply(AlertAction.Close, At);

        var refused = Assert.Throws<DomainRuleViolation>(() => alert.Apply(AlertAction.Acknowledge, At));

        Assert.Equal("alert-closed", refused.Code);
        Assert.Equal(AlertStatus.Closed, alert.Status);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public void EC_MSG_002_an_older_enrolment_event_does_not_undo_a_newer_one()
    {
        var newer = Guid.NewGuid();
        var enrolment = Enrolment.Start(Guid.NewGuid(), Programme.HeartFailure, newer, Tier.High, At);

        Assert.False(enrolment.ApplyIfNewer(Guid.NewGuid(), Tier.Low, At.AddMinutes(-10)));
        Assert.False(enrolment.ApplyIfNewer(Guid.NewGuid(), Tier.Low, At));
        Assert.Equal((Tier.High, newer), (enrolment.Tier, enrolment.EnrolmentId));
        Assert.True(enrolment.ApplyIfNewer(newer, Tier.Medium, At.AddMinutes(5)));
        Assert.Equal(Tier.Medium, enrolment.Tier);
    }
}
