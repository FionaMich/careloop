using CareLoop.Platform.Messaging;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace CareLoop.Platform.Data;

/// <summary>Base for every service's own DbContext: adds the outbox envelope mapping and the idempotency table.</summary>
public abstract class CareLoopDbContext(DbContextOptions options) : DbContext(options)
{
    public const string WolverineSchema = "wolverine";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.MapWolverineEnvelopeStorage(WolverineSchema);

        // Wolverine creates and upgrades its own tables at startup; EF migrations own only the service's tables.
        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => e.GetSchema() == WolverineSchema))
        {
            entity.SetIsTableExcludedFromMigrations(true);
        }

        modelBuilder.Entity<ProcessedEvent>(e =>
        {
            e.ToTable("processed_events");
            e.HasKey(p => new { p.EventId, p.Consumer });
            e.Property(p => p.Consumer).HasMaxLength(200);
        });
    }
}
