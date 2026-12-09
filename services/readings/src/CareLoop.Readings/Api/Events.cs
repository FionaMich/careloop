using CareLoop.Readings.Domain;
using CareLoop.Platform.Messaging;
using Wolverine.Attributes;

namespace CareLoop.Readings.Api;

// The service's asynchronous API on exchange careloop.readings. Ids, codes and numbers only.
// A breaking change is a new .v2 type beside the old one.

[MessageIdentity("ReadingRecorded.v1")]
public sealed record ReadingRecorded(Guid ReadingId, Guid PatientId, ReadingKind Kind, int? Systolic, int? Diastolic, decimal? Value, DateTimeOffset RecordedAt) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

[MessageIdentity("AlertRaised.v1")]
public sealed record AlertRaised(Guid AlertId, Guid PatientId, ReadingKind Kind, Guid ThresholdId, Guid ReadingId, Tier? Tier) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

[MessageIdentity("AlertClosed.v1")]
public sealed record AlertClosed(Guid AlertId, Guid PatientId, ReadingKind Kind) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

/// <summary>Consumed from care-record's exchange. Mirrors care-record's PatientEnrolled.v1 contract field for field.</summary>
[MessageIdentity("PatientEnrolled.v1")]
public sealed record PatientEnrolled(Guid PatientId, Guid EnrolmentId, Programme Programme, Tier Tier) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}
