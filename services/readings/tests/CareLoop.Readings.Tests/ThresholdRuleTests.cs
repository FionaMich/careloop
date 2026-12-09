using CareLoop.Readings.Domain;

namespace CareLoop.Readings.Tests;

public sealed class ThresholdRuleTests
{
    private static readonly DateTimeOffset Day0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static List<(DateTimeOffset, decimal)> Daily(params decimal[] values) =>
        values.Select((v, i) => (Day0.AddDays(i), v)).ToList();

    [Theory]
    [InlineData(null, "140", 1, "141", true)]
    [InlineData(null, "140", 1, "140", false)]
    [InlineData("4", "11", 1, "3.9", true)]
    [InlineData("4", "11", 2, "3.9", false)]
    public void A_range_threshold_breaches_outside_its_limits_once_enough_consecutive_readings_do(string? lower, string? upper, int consecutive, string latest, bool breached)
    {
        var threshold = Threshold.Define(Guid.NewGuid(), Programme.Diabetes, Metric.Glucose, ThresholdRule.OutsideRange,
            lower is null ? null : decimal.Parse(lower), upper is null ? null : decimal.Parse(upper), null, consecutive, Day0);

        Assert.Equal(breached, threshold.IsBreachedBy(Daily(6m, decimal.Parse(latest))));
    }

    [Fact]
    public void A_rise_threshold_compares_against_the_lowest_value_inside_its_window_only()
    {
        var rise = Threshold.Define(Guid.NewGuid(), Programme.HeartFailure, Metric.Weight, ThresholdRule.RiseWithinDays, null, 2, 3, 1, Day0);

        Assert.False(rise.IsBreachedBy(Daily(70m)));
        Assert.True(rise.IsBreachedBy(Daily(70m, 71m, 72.1m)));
        Assert.False(rise.IsBreachedBy(Daily(70m, 71m, 71.5m, 72m, 72.5m)));
    }

    [Theory]
    [InlineData(ThresholdRule.OutsideRange, null, null, null, 1)]
    [InlineData(ThresholdRule.OutsideRange, "11", "4", null, 1)]
    [InlineData(ThresholdRule.OutsideRange, null, "140", 3, 1)]
    [InlineData(ThresholdRule.RiseWithinDays, null, "2", null, 1)]
    [InlineData(ThresholdRule.RiseWithinDays, "1", "2", 3, 1)]
    [InlineData(ThresholdRule.OutsideRange, null, "140", null, 0)]
    public void An_incoherent_threshold_cannot_be_defined(ThresholdRule rule, string? lower, string? upper, int? windowDays, int consecutive)
    {
        Assert.NotNull(Threshold.Validate(rule, lower is null ? null : decimal.Parse(lower), upper is null ? null : decimal.Parse(upper), windowDays, consecutive));
    }
}
