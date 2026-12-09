namespace CareLoop.Readings.Domain;

public enum ThresholdRule
{
    /// <summary>Breached when the value is below Lower or above Upper.</summary>
    OutsideRange,

    /// <summary>Breached when the value is more than Upper above the lowest value in the previous WindowDays days.</summary>
    RiseWithinDays,
}

/// <summary>A clinician's rule for one metric in one programme. Applies only to patients enrolled in that programme.</summary>
public sealed class Threshold
{
    private Threshold()
    {
    }

    public Guid Id { get; private set; }

    public Programme Programme { get; private set; }

    public Metric Metric { get; private set; }

    public ThresholdRule Rule { get; private set; }

    public decimal? Lower { get; private set; }

    public decimal? Upper { get; private set; }

    public int? WindowDays { get; private set; }

    public int ConsecutiveRequired { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    public ReadingKind Kind => PlausibilityRules.ByMetric[Metric].Kind;

    public static string? Validate(ThresholdRule rule, decimal? lower, decimal? upper, int? windowDays, int consecutiveRequired) => rule switch
    {
        _ when consecutiveRequired is < 1 or > 10 => "Consecutive readings required is between 1 and 10.",
        ThresholdRule.OutsideRange when lower is null && upper is null => "A range needs a lower or an upper limit.",
        ThresholdRule.OutsideRange when lower >= upper => "The lower limit must be below the upper limit.",
        ThresholdRule.OutsideRange when windowDays is not null => "A range has no window.",
        ThresholdRule.RiseWithinDays when upper is not > 0 || lower is not null => "A rise needs a positive upper (the rise) and no lower.",
        ThresholdRule.RiseWithinDays when windowDays is not (>= 1 and <= 30) => "A rise needs a window of 1 to 30 days.",
        _ => null,
    };

    public static Threshold Define(Guid id, Programme programme, Metric metric, ThresholdRule rule, decimal? lower, decimal? upper, int? windowDays, int consecutiveRequired, DateTimeOffset at)
    {
        var threshold = new Threshold { Id = id, Programme = programme, Metric = metric };
        threshold.Redefine(rule, lower, upper, windowDays, consecutiveRequired, at);
        return threshold;
    }

    public void Redefine(ThresholdRule rule, decimal? lower, decimal? upper, int? windowDays, int consecutiveRequired, DateTimeOffset at)
    {
        if (Validate(rule, lower, upper, windowDays, consecutiveRequired) is { } error)
        {
            throw new ArgumentException(error);
        }

        (Rule, Lower, Upper, WindowDays, ConsecutiveRequired, UpdatedAt) = (rule, lower, upper, windowDays, consecutiveRequired, at);
    }

    /// <summary>
    /// True when the last <see cref="ConsecutiveRequired"/> points of <paramref name="history"/> all breach.
    /// History is this patient's values for this metric, oldest first, ending with the reading being judged.
    /// </summary>
    public bool IsBreachedBy(IReadOnlyList<(DateTimeOffset At, decimal Value)> history) =>
        history.Count >= ConsecutiveRequired
        && Enumerable.Range(history.Count - ConsecutiveRequired, ConsecutiveRequired).All(i => BreachesAt(history, i));

    private bool BreachesAt(IReadOnlyList<(DateTimeOffset At, decimal Value)> history, int index)
    {
        var (at, value) = history[index];
        return Rule switch
        {
            ThresholdRule.OutsideRange => value < Lower || value > Upper,
            ThresholdRule.RiseWithinDays => history.Take(index)
                .Where(h => h.At >= at.AddDays(-WindowDays!.Value) && h.At < at)
                .Select(h => (decimal?)h.Value)
                .Min() is { } lowest && value - lowest > Upper,
            _ => false,
        };
    }
}
