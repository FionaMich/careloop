using CareLoop.Platform.Messaging;
using Wolverine.Attributes;

namespace CareLoop.EpicIntegration.Api;

// The service's asynchronous API on exchange careloop.epic-integration. Ids and counts only: never a token,
// a name or clinical text. A breaking change is a new .v2 type beside the old one.

[MessageIdentity("EpicSummarySynced.v1")]
public sealed record EpicSummarySynced(Guid PatientId, string EpicPatientId, int ConditionCount, int MedicationCount, int ObservationCount, DateTimeOffset SyncedAt) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

/// <summary>Epic merged the linked record into another; the link now follows the surviving Epic patient id.</summary>
[MessageIdentity("EpicPatientMerged.v1")]
public sealed record EpicPatientMerged(Guid PatientId, string PreviousEpicPatientId, string EpicPatientId) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}
