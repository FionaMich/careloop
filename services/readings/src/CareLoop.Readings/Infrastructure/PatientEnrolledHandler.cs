using CareLoop.Platform.Messaging;
using CareLoop.Readings.Api;
using CareLoop.Readings.Domain;

namespace CareLoop.Readings.Infrastructure;

/// <summary>Learns which programmes a patient is in; thresholds apply only to those programmes.</summary>
public static class PatientEnrolledHandler
{
    public static async Task Handle(PatientEnrolled message, ReadingsDb db, CancellationToken cancellationToken)
    {
        if (!await db.TryClaimAsync(message, nameof(PatientEnrolledHandler), cancellationToken))
        {
            return;
        }

        var existing = await db.Enrolments.FindAsync([message.PatientId, message.Programme], cancellationToken);
        if (existing is null)
        {
            db.Enrolments.Add(Enrolment.Start(message.PatientId, message.Programme, message.EnrolmentId, message.Tier, message.OccurredAt));
        }
        else
        {
            existing.ApplyIfNewer(message.EnrolmentId, message.Tier, message.OccurredAt);
        }
    }
}
