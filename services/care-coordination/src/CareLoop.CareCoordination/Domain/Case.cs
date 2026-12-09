using CareLoop.Platform;

namespace CareLoop.CareCoordination.Domain;

public sealed class Case
{
    public const string AlertsResolved = "alerts_resolved";

    private readonly List<CaseReason> reasons = [];

    private Case()
    {
    }

    public Guid Id { get; private set; }

    public Guid PatientId { get; private set; }

    public CaseState State { get; private set; }

    public Priority Priority { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>A staff id, never a name; the Power Apps worklist joins names from care-record.</summary>
    public string? AssignedTo { get; private set; }

    public string? OutcomeCode { get; private set; }

    public IReadOnlyList<CaseReason> Reasons => reasons;

    public static Case Open(Guid patientId, CaseReason first, Priority priority, DateTimeOffset openedAt)
    {
        var @case = new Case { Id = Guid.CreateVersion7(), PatientId = patientId, State = CaseState.Open, Priority = priority, OpenedAt = openedAt };
        @case.reasons.Add(first);
        return @case;
    }

    /// <summary>A new reason joins the open case and can only raise its priority.</summary>
    public void AddReason(CaseReason reason, Priority priority)
    {
        reasons.Add(reason);
        Raise(priority);
    }

    public void Raise(Priority priority) => Priority = (Priority)Math.Max((int)Priority, (int)priority);

    /// <summary>Re-ranks the case when the patient's tier becomes known or changes; never lowers it.</summary>
    public void Reprioritise(CareTier tier)
    {
        foreach (var reason in reasons.Where(r => r.AlertClosedAt is null && r.AlertKind is not null))
        {
            Raise(PriorityRules.For(tier, reason.AlertKind));
        }
    }

    /// <summary>Marks the alert's reason closed; closes the case when no open reason remains. Returns true if the case closed.</summary>
    public bool CloseAlert(Guid alertId, DateTimeOffset now)
    {
        var reason = reasons.SingleOrDefault(r => r.SourceId == alertId);
        if (reason is null || reason.AlertClosedAt is not null)
        {
            return false;
        }

        reason.AlertClosedAt = now;
        if (State == CaseState.Closed || reasons.Any(r => r.AlertClosedAt is null))
        {
            return false;
        }

        Close(AlertsResolved, now);
        return true;
    }

    public void Acknowledge(Guid reasonId, DateTimeOffset now)
    {
        EnsureNotClosed();
        var reason = reasons.Single(r => r.Id == reasonId);
        if (reason.AlertClosedAt is not null)
        {
            throw new DomainRuleViolation("alert_already_closed", "The alert behind this reason is already closed, so it cannot be acknowledged.");
        }

        reason.AcknowledgedAt ??= now;
        State = CaseState.InProgress;
    }

    public void Assign(string staffId)
    {
        EnsureNotClosed();
        AssignedTo = staffId;
        State = CaseState.InProgress;
    }

    public void Close(string outcomeCode, DateTimeOffset now)
    {
        EnsureNotClosed();
        State = CaseState.Closed;
        ClosedAt = now;
        OutcomeCode = outcomeCode;
    }

    private void EnsureNotClosed()
    {
        if (State == CaseState.Closed)
        {
            throw new DomainRuleViolation("case_closed", "The case is already closed.");
        }
    }
}

public sealed class CaseReason
{
    private CaseReason()
    {
    }

    public Guid Id { get; private set; }

    public Guid CaseId { get; private set; }

    public Guid PatientId { get; private set; }

    public ReasonKind Kind { get; private set; }

    /// <summary>The alert id (for AlertRaised) the reason came from; unique, so one alert is never counted twice.</summary>
    public Guid SourceId { get; private set; }

    /// <summary>Threshold row id or reason code.</summary>
    public string Code { get; private set; } = "";

    public string? AlertKind { get; private set; }

    public DateTimeOffset ObservedAt { get; private set; }

    public DateTimeOffset? AlertClosedAt { get; internal set; }

    public DateTimeOffset? AcknowledgedAt { get; internal set; }

    public static CaseReason Alert(Guid alertId, Guid patientId, string alertKind, Guid thresholdId, DateTimeOffset observedAt) => new()
    {
        Id = Guid.CreateVersion7(),
        PatientId = patientId,
        Kind = ReasonKind.AlertRaised,
        SourceId = alertId,
        Code = thresholdId.ToString(),
        AlertKind = alertKind,
        ObservedAt = observedAt,
    };
}

public sealed class PatientContext(Guid patientId, string programme, CareTier tier, DateTimeOffset enrolledAt)
{
    public Guid PatientId { get; private set; } = patientId;

    public string Programme { get; private set; } = programme;

    public CareTier Tier { get; private set; } = tier;

    public DateTimeOffset EnrolledAt { get; private set; } = enrolledAt;

    public void Update(string programme, CareTier tier, DateTimeOffset enrolledAt)
    {
        Programme = programme;
        Tier = tier;
        EnrolledAt = enrolledAt;
    }
}
