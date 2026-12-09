namespace CareLoop.Readings.Domain;

/// <summary>
/// Readings' copy of a care-record enrolment, learned from PatientEnrolled.v1. Only the newest event per
/// patient and programme wins, judged by the event's OccurredAt, so a late older event cannot undo a newer one.
/// </summary>
public sealed class Enrolment
{
    private Enrolment()
    {
    }

    public Guid PatientId { get; private set; }

    public Programme Programme { get; private set; }

    public Guid EnrolmentId { get; private set; }

    public Tier Tier { get; private set; }

    public DateTimeOffset LastEventAt { get; private set; }

    public static Enrolment Start(Guid patientId, Programme programme, Guid enrolmentId, Tier tier, DateTimeOffset eventAt) =>
        new() { PatientId = patientId, Programme = programme, EnrolmentId = enrolmentId, Tier = tier, LastEventAt = eventAt.ToUniversalTime() };

    public bool ApplyIfNewer(Guid enrolmentId, Tier tier, DateTimeOffset eventAt)
    {
        if (eventAt <= LastEventAt)
        {
            return false;
        }

        (EnrolmentId, Tier, LastEventAt) = (enrolmentId, tier, eventAt.ToUniversalTime());
        return true;
    }
}
