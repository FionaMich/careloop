using CareLoop.Platform.Data;
using CareLoop.Readings.Domain;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Readings.Infrastructure;

public sealed class ReadingsDb(DbContextOptions<ReadingsDb> options) : CareLoopDbContext(options)
{
    public DbSet<Reading> Readings => Set<Reading>();

    public DbSet<Threshold> Thresholds => Set<Threshold>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<AlertReading> AlertReadings => Set<AlertReading>();

    public DbSet<Enrolment> Enrolments => Set<Enrolment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Reading>(e =>
        {
            e.Property(r => r.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.Source).HasConversion<string>().HasMaxLength(10);
            e.Property(r => r.Value).HasPrecision(6, 2);
            e.Property(r => r.Unit).HasMaxLength(10);
            e.HasIndex(r => new { r.PatientId, r.Kind, r.RecordedAt });
        });

        modelBuilder.Entity<Threshold>(e =>
        {
            e.Property(t => t.Programme).HasConversion<string>().HasMaxLength(20);
            e.Property(t => t.Metric).HasConversion<string>().HasMaxLength(20);
            e.Property(t => t.Rule).HasConversion<string>().HasMaxLength(20);
            e.Property(t => t.Lower).HasPrecision(6, 2);
            e.Property(t => t.Upper).HasPrecision(6, 2);
            e.HasIndex(t => new { t.Programme, t.Metric }).IsUnique();
            e.HasData(ThresholdDefaults.All);
        });

        modelBuilder.Entity<Alert>(e =>
        {
            e.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(a => a.Tier).HasConversion<string>().HasMaxLength(10);
            e.Property(a => a.ObservedValue).HasPrecision(6, 2);
            e.HasIndex(a => new { a.PatientId, a.Kind }).IsUnique().HasFilter("status <> 'Closed'").HasDatabaseName("ix_alerts_one_open_per_patient_kind");
            e.HasMany(a => a.Readings).WithOne().HasForeignKey(r => r.AlertId);
            e.Navigation(a => a.Readings).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<AlertReading>(e =>
        {
            e.HasKey(r => new { r.AlertId, r.ReadingId });
            e.Property(r => r.ObservedValue).HasPrecision(6, 2);
            e.HasOne<Reading>().WithMany().HasForeignKey(r => r.ReadingId);
            e.HasOne<Threshold>().WithMany().HasForeignKey(r => r.ThresholdId);
        });

        modelBuilder.Entity<Enrolment>(e =>
        {
            e.HasKey(x => new { x.PatientId, x.Programme });
            e.Property(x => x.Programme).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Tier).HasConversion<string>().HasMaxLength(10);
        });
    }
}
