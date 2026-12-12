using CareLoop.EpicIntegration.Domain;
using CareLoop.Platform.Data;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.EpicIntegration.Infrastructure;

public sealed class EpicIntegrationDb(DbContextOptions<EpicIntegrationDb> options) : CareLoopDbContext(options), IDataProtectionKeyContext
{
    /// <summary>Data Protection key ring, so every replica unprotects the Epic tokens its siblings protected.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<EpicLink> EpicLinks => Set<EpicLink>();

    public DbSet<SmartSession> SmartSessions => Set<SmartSession>();

    public DbSet<EpicSummary> EpicSummaries => Set<EpicSummary>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<EpicLink>(e =>
        {
            e.HasKey(l => l.PatientId);
            e.Property(l => l.EpicPatientId).HasMaxLength(200);
            e.Property(l => l.EpicBaseUrl).HasMaxLength(500);
            e.HasIndex(l => l.LastSyncedAt);
        });

        modelBuilder.Entity<SmartSession>(e =>
        {
            e.HasKey(s => s.State);
            e.Property(s => s.State).HasMaxLength(64);
            e.Property(s => s.Issuer).HasMaxLength(500);
            e.Property(s => s.RedirectUri).HasMaxLength(500);
            e.Property(s => s.RequestedEpicPatientId).HasMaxLength(64);
        });

        modelBuilder.Entity<EpicSummary>(e =>
        {
            e.HasKey(s => s.PatientId);
            e.Property(s => s.EpicPatientId).HasMaxLength(200);
            e.Property(s => s.EpicVersionId).HasMaxLength(100);
            e.Property(s => s.Payload).HasColumnType("jsonb");
        });
    }
}
