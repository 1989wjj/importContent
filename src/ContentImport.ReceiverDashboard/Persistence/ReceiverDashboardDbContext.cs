using Microsoft.EntityFrameworkCore;

namespace ContentImport.ReceiverDashboard.Persistence;

public sealed class ReceiverDashboardDbContext : DbContext
{
    public ReceiverDashboardDbContext(DbContextOptions<ReceiverDashboardDbContext> options)
        : base(options)
    {
    }

    public DbSet<ReceivedImportEventEntity> ReceivedImportEvents => Set<ReceivedImportEventEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ReceivedImportEventEntity>(entity =>
        {
            entity.ToTable("ReceivedImportEvents");
            entity.HasKey(importEvent => importEvent.ImportRunId);

            entity.Property(importEvent => importEvent.ImportRunId).HasMaxLength(64);
            entity.Property(importEvent => importEvent.SourceSystem).HasMaxLength(100).IsRequired();
            entity.Property(importEvent => importEvent.ImportedByContentTypeJson).IsRequired();
            entity.Property(importEvent => importEvent.PayloadJson).IsRequired();
            entity.Property(importEvent => importEvent.StartedAtUtc).IsRequired();
            entity.Property(importEvent => importEvent.CompletedAtUtc).IsRequired();
            entity.Property(importEvent => importEvent.ReceivedAtUtc).IsRequired();
            entity.Property(importEvent => importEvent.ProcessedAtUtc).IsRequired();

            entity.HasIndex(importEvent => importEvent.ReceivedAtUtc);
            entity.HasIndex(importEvent => importEvent.ProcessedAtUtc);
            entity.HasIndex(importEvent => importEvent.SourceSystem);
        });
    }
}
