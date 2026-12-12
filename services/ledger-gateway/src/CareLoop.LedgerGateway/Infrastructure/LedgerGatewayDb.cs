using CareLoop.LedgerGateway.Domain;
using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.LedgerGateway.Infrastructure;

public sealed class LedgerGatewayDb(DbContextOptions<LedgerGatewayDb> options) : CareLoopDbContext(options)
{
    public DbSet<PatientSalt> PatientSalts => Set<PatientSalt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<PatientSalt>(e =>
        {
            e.ToTable("patient_salts");
            e.HasKey(s => s.PatientId);
            e.Property(s => s.Salt).HasMaxLength(32);
        });
    }
}
