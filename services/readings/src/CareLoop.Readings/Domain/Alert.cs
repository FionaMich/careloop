using CareLoop.Platform;

namespace CareLoop.Readings.Domain;

public enum AlertStatus { Raised, Acknowledged, Closed }

public enum AlertAction { Acknowledge, Close }

/// <summary>A reading that breached a threshold while this alert was open. The alert's first reading is one too.</summary>
public sealed record AlertReading(Guid AlertId, Guid ReadingId, Guid PatientId, Guid ThresholdId, decimal ObservedValue);

/// <summary>
/// At most one open (Raised or Acknowledged) alert per patient and reading kind; a unique index enforces it.
/// The reason is ids and the observed number only, never free text.
/// </summary>
public sealed class Alert
{
    // A repeat of the current state is accepted and changes nothing, so a retried request converges.
    private static readonly Dictionary<(AlertStatus From, AlertAction Action), AlertStatus> Transitions = new()
    {
        [(AlertStatus.Raised, AlertAction.Acknowledge)] = AlertStatus.Acknowledged,
        [(AlertStatus.Raised, AlertAction.Close)] = AlertStatus.Closed,
        [(AlertStatus.Acknowledged, AlertAction.Acknowledge)] = AlertStatus.Acknowledged,
        [(AlertStatus.Acknowledged, AlertAction.Close)] = AlertStatus.Closed,
        [(AlertStatus.Closed, AlertAction.Close)] = AlertStatus.Closed,
    };

    private readonly List<AlertReading> readings = [];

    private Alert()
    {
    }

    public Guid Id { get; private set; }

    public Guid PatientId { get; private set; }

    public ReadingKind Kind { get; private set; }

    public AlertStatus Status { get; private set; }

    public Guid ThresholdId { get; private set; }

    public Guid ReadingId { get; private set; }

    public decimal ObservedValue { get; private set; }

    public Tier? Tier { get; private set; }

    public DateTimeOffset RaisedAt { get; private set; }

    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public IReadOnlyList<AlertReading> Readings => readings;

    public static Alert Raise(Guid id, Reading reading, Threshold threshold, decimal observedValue, Tier? tier, DateTimeOffset at)
    {
        var alert = new Alert
        {
            Id = id,
            PatientId = reading.PatientId,
            Kind = reading.Kind,
            Status = AlertStatus.Raised,
            ThresholdId = threshold.Id,
            ReadingId = reading.Id,
            ObservedValue = observedValue,
            Tier = tier,
            RaisedAt = at,
        };
        alert.Attach(reading, threshold, observedValue);
        return alert;
    }

    public void Attach(Reading reading, Threshold threshold, decimal observedValue) =>
        readings.Add(new AlertReading(Id, reading.Id, PatientId, threshold.Id, observedValue));

    /// <summary>Returns true when the status changed. Refuses a transition the table does not allow.</summary>
    public bool Apply(AlertAction action, DateTimeOffset at)
    {
        if (!Transitions.TryGetValue((Status, action), out var next))
        {
            throw new DomainRuleViolation("alert-closed", $"A {Status.ToString().ToLowerInvariant()} alert cannot be {action.ToString().ToLowerInvariant()}d.");
        }

        if (next == Status)
        {
            return false;
        }

        Status = next;
        if (next == AlertStatus.Acknowledged)
        {
            AcknowledgedAt = at;
        }
        else
        {
            ClosedAt = at;
        }

        return true;
    }
}
