using Microsoft.EntityFrameworkCore;

namespace CareLoop.Platform.Messaging;

/// <summary>One row per (event, consumer) the service has applied. The primary key is the idempotency guarantee.</summary>
public sealed record ProcessedEvent(Guid EventId, string Consumer, DateTimeOffset ProcessedAt);

public static class IdempotentConsumer
{
    /// <summary>
    /// Returns false when this consumer already applied the event, so the handler returns without effect.
    /// Otherwise records the claim in the handler's unit of work: it commits with the handler's changes or not
    /// at all. Two concurrent deliveries both reaching SaveChanges collide on the primary key; the loser is
    /// retried by the messaging error policy and then finds the claim.
    /// </summary>
    public static async Task<bool> TryClaimAsync(this DbContext db, IntegrationEvent @event, string consumer, CancellationToken cancellationToken = default)
    {
        var processed = db.Set<ProcessedEvent>();
        if (await processed.AnyAsync(p => p.EventId == @event.EventId && p.Consumer == consumer, cancellationToken))
        {
            return false;
        }

        processed.Add(new ProcessedEvent(@event.EventId, consumer, DateTimeOffset.UtcNow));
        return true;
    }
}
