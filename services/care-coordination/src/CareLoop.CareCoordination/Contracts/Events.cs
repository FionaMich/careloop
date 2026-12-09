using CareLoop.Platform.Messaging;
using Wolverine.Attributes;

namespace CareLoop.CareCoordination.Contracts;

public static class Inboxes
{
    public const string Queue = "care-coordination.inbox";
}

// Message identities are the cross-service wire names, so they do not follow this assembly's namespace.
// Kind and Tier are strings on the wire so a value added upstream never breaks deserialisation here.

/// <summary>From care-record.</summary>
[MessageIdentity("PatientEnrolled.v1")]
public sealed record PatientEnrolled(Guid PatientId, string Programme, string Tier, DateTimeOffset EnrolledAt) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

/// <summary>From readings.</summary>
[MessageIdentity("AlertRaised.v1")]
public sealed record AlertRaised(Guid AlertId, Guid PatientId, string Kind, Guid ThresholdId, Guid ReadingId) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

/// <summary>From readings.</summary>
[MessageIdentity("AlertClosed.v1")]
public sealed record AlertClosed(Guid AlertId, Guid PatientId) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

[MessageIdentity("CaseOpened.v1")]
public sealed record CaseOpened(Guid CaseId, Guid PatientId, string Priority) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

[MessageIdentity("CaseClosed.v1")]
public sealed record CaseClosed(Guid CaseId, Guid PatientId, string OutcomeCode) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}
