using CareLoop.Assistant.Domain;
using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Assistant.Infrastructure;

public sealed class AssistantDb(DbContextOptions<AssistantDb> options) : CareLoopDbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<AiEvent> AiEvents => Set<AiEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Conversation>(e => e.HasIndex(c => c.PatientId));

        modelBuilder.Entity<Message>(e =>
        {
            e.Property(m => m.Role).HasConversion<string>().HasMaxLength(10);
            e.Property(m => m.Outcome).HasConversion<string>().HasMaxLength(20);
            e.Property(m => m.Citations).HasColumnType("jsonb");
            e.HasIndex(m => new { m.ConversationId, m.SentAt });
            e.HasOne<Conversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AiEvent>(e =>
        {
            e.Property(a => a.Role).HasConversion<string>().HasMaxLength(10);
            e.Property(a => a.Outcome).HasConversion<string>().HasMaxLength(20);
            e.Property(a => a.Model).HasMaxLength(60);
            e.Property(a => a.Provider).HasMaxLength(20);
            e.Property(a => a.Region).HasMaxLength(10);
            e.Property(a => a.Sources).HasColumnType("jsonb");
            e.Property(a => a.RetrievalStages).HasColumnType("jsonb");
            e.HasIndex(a => new { a.PatientId, a.OccurredAt });
        });
    }
}
