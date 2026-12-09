using CareLoop.CareCoordination.Domain;
using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareCoordination.Infrastructure;

public sealed class CareCoordinationDb(DbContextOptions<CareCoordinationDb> options) : CareLoopDbContext(options)
{
    public DbSet<Case> Cases => Set<Case>();

    public DbSet<CaseReason> CaseReasons => Set<CaseReason>();

    public DbSet<PatientContext> PatientContexts => Set<PatientContext>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Case>(e =>
        {
            e.ToTable("cases");
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.State).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.AssignedTo).HasMaxLength(100);
            e.Property(c => c.OutcomeCode).HasMaxLength(100);
            // At most one live case per patient, enforced by the database so a race cannot open a second (EC-COORD-001).
            e.HasIndex(c => c.PatientId).IsUnique().HasFilter("state <> 'Closed'");
            e.HasIndex(c => new { c.State, c.Priority, c.OpenedAt });
            e.HasMany(c => c.Reasons).WithOne().HasForeignKey(r => r.CaseId).OnDelete(DeleteBehavior.Cascade);
            e.Navigation(c => c.Reasons).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<CaseReason>(e =>
        {
            e.ToTable("case_reasons");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(r => r.Code).HasMaxLength(100);
            e.Property(r => r.AlertKind).HasMaxLength(50);
            e.HasIndex(r => r.SourceId).IsUnique();
        });

        modelBuilder.Entity<PatientContext>(e =>
        {
            e.ToTable("patient_contexts");
            e.HasKey(p => p.PatientId);
            e.Property(p => p.PatientId).ValueGeneratedNever();
            e.Property(p => p.Programme).HasMaxLength(100);
            e.Property(p => p.Tier).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(p => new { p.Programme, p.Tier });
        });
    }
}
