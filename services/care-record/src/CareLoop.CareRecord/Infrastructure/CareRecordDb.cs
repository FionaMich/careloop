using CareLoop.CareRecord.Domain;
using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareRecord.Infrastructure;

public sealed class CareRecordDb(DbContextOptions<CareRecordDb> options) : CareLoopDbContext(options)
{
    public DbSet<Patient> Patients => Set<Patient>();

    public DbSet<ProgrammeEnrolment> Enrolments => Set<ProgrammeEnrolment>();

    public DbSet<Medicine> Medicines => Set<Medicine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Patient>(e =>
        {
            e.ToTable("patients");
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Mrn).HasConversion(m => m.Value, v => Mrn.Parse(v)).HasMaxLength(32);
            e.HasIndex(p => p.Mrn).IsUnique();
            e.Property(p => p.GivenName).HasMaxLength(100);
            e.Property(p => p.FamilyName).HasMaxLength(100);
            e.Property(p => p.Email).HasMaxLength(254);
            e.Property(p => p.Sex).HasConversion<string>().HasMaxLength(16);
            e.HasMany(p => p.Enrolments).WithOne().HasForeignKey(x => x.PatientId);
            e.Navigation(p => p.Enrolments).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<ProgrammeEnrolment>(e =>
        {
            e.ToTable("programme_enrolments");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Programme).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Tier).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => new { x.PatientId, x.Programme }).IsUnique();
        });

        modelBuilder.Entity<Medicine>(e =>
        {
            e.ToTable("medicines");
            e.Property(m => m.Id).ValueGeneratedNever();
            e.HasOne<Patient>().WithMany().HasForeignKey(m => m.PatientId);
            e.HasIndex(m => m.PatientId);
            e.Property(m => m.Name).HasMaxLength(200);
            e.Property(m => m.DoseAmount).HasPrecision(9, 3);
            e.Property(m => m.DoseUnit).HasConversion<string>().HasMaxLength(16);
            e.Property(m => m.ScheduleKind).HasConversion<string>().HasMaxLength(16);
            e.Ignore(m => m.Dose);
        });
    }
}
