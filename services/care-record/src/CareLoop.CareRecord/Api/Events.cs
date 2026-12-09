using CareLoop.CareRecord.Domain;
using CareLoop.Platform.Messaging;
using Wolverine.Attributes;

namespace CareLoop.CareRecord.Api;

// The service's asynchronous API on exchange careloop.care-record. Identifiers, codes and flags only:
// never a name, MRN, date of birth or contact detail. A breaking change is a new .v2 type beside this one.

[MessageIdentity("PatientRegistered.v1")]
public sealed record PatientRegistered(Guid PatientId) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

[MessageIdentity("PatientEnrolled.v1")]
public sealed record PatientEnrolled(Guid PatientId, Guid EnrolmentId, Programme Programme, Tier Tier, DateTimeOffset EnrolledAt) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

[MessageIdentity("MedicinePrescribed.v1")]
public sealed record MedicinePrescribed(Guid PatientId, Guid MedicineId, bool HighRisk) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}
