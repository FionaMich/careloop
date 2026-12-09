using CareLoop.CareCoordination.Contracts;
using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using CareLoop.Platform.Logging;
using CareLoop.Platform.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wolverine;

namespace CareLoop.CareCoordination.Handlers;

// Every handler claims the event first (the inbox) and runs inside Wolverine's EF transaction, so the claim,
// the case changes and the outgoing events commit together or not at all.

public static class PatientEnrolledHandler
{
    public static async Task Handle(PatientEnrolled message, CareCoordinationDb db, ILogger<PatientEnrolled> logger, CancellationToken cancellationToken)
    {
        if (!await db.TryClaimAsync(message, nameof(PatientEnrolledHandler), cancellationToken))
        {
            return;
        }

        var tier = Enum.TryParse<CareTier>(message.Tier, ignoreCase: true, out var parsed) ? parsed : CareTier.Medium;
        var context = await db.PatientContexts.FindAsync([message.PatientId], cancellationToken);
        if (context is null)
        {
            db.PatientContexts.Add(new PatientContext(message.PatientId, message.Programme, tier, message.EnrolledAt));
        }
        else if (context.EnrolledAt <= message.EnrolledAt)
        {
            context.Update(message.Programme, tier, message.EnrolledAt);
        }
        else
        {
            return;
        }

        var open = await db.Cases.Include(c => c.Reasons).SingleOrDefaultAsync(c => c.PatientId == message.PatientId && c.State != CaseState.Closed, cancellationToken);
        open?.Reprioritise(tier);
        using var scope = logger.BeginPatientScope(message.PatientId);
        logger.LogInformation("Patient context updated, tier {Tier}", tier);
    }
}

public static class AlertRaisedHandler
{
    public static async Task<OutgoingMessages> Handle(AlertRaised message, CareCoordinationDb db, ILogger<AlertRaised> logger, CancellationToken cancellationToken)
    {
        var outgoing = new OutgoingMessages();
        if (!await db.TryClaimAsync(message, nameof(AlertRaisedHandler), cancellationToken)
            || await db.CaseReasons.AnyAsync(r => r.SourceId == message.AlertId, cancellationToken))
        {
            return outgoing;
        }

        // Without an enrolment event yet, rank as Medium; PatientEnrolledHandler raises it when the tier arrives.
        var tier = (await db.PatientContexts.FindAsync([message.PatientId], cancellationToken))?.Tier ?? CareTier.Medium;
        var priority = PriorityRules.For(tier, message.Kind);
        var reason = CaseReason.Alert(message.AlertId, message.PatientId, message.Kind, message.ThresholdId, message.OccurredAt);
        var open = await db.Cases.SingleOrDefaultAsync(c => c.PatientId == message.PatientId && c.State != CaseState.Closed, cancellationToken);
        using var scope = logger.BeginPatientScope(message.PatientId);
        if (open is null)
        {
            var created = Case.Open(message.PatientId, reason, priority, message.OccurredAt);
            db.Cases.Add(created);
            outgoing.Add(new CaseOpened(created.Id, created.PatientId, created.Priority.ToString()));
            logger.LogInformation("Opened case {CaseId} at priority {Priority}", created.Id, created.Priority);
        }
        else
        {
            open.AddReason(reason, priority);
            logger.LogInformation("Added a reason to case {CaseId}, priority now {Priority}", open.Id, open.Priority);
        }

        return outgoing;
    }
}

public static class AlertClosedHandler
{
    public static async Task<OutgoingMessages> Handle(AlertClosed message, CareCoordinationDb db, ILogger<AlertClosed> logger, CancellationToken cancellationToken)
    {
        var outgoing = new OutgoingMessages();
        if (!await db.TryClaimAsync(message, nameof(AlertClosedHandler), cancellationToken))
        {
            return outgoing;
        }

        var @case = await db.Cases.Include(c => c.Reasons).SingleOrDefaultAsync(c => c.Reasons.Any(r => r.SourceId == message.AlertId), cancellationToken);
        if (@case?.CloseAlert(message.AlertId, message.OccurredAt) == true)
        {
            outgoing.Add(new CaseClosed(@case.Id, @case.PatientId, @case.OutcomeCode!));
            using var scope = logger.BeginPatientScope(message.PatientId);
            logger.LogInformation("Closed case {CaseId}, no open alerts remain", @case.Id);
        }

        return outgoing;
    }
}
