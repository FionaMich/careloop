namespace CareLoop.Platform.Messaging;

/// <summary>
/// Base of every event a service publishes. Events carry identifiers, codes and flags only: never names,
/// dates of birth, contact details or free text about a patient.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;

    public abstract int Version { get; }

    /// <summary>Patient id as a string, so every event about one patient lands in one ordered partition.</summary>
    public abstract string PartitionKey { get; }
}
