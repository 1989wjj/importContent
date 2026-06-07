using ContentImport.Modules.WcmsImport.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

public sealed class WcmsImportDbContext : DbContext
{
    public WcmsImportDbContext(DbContextOptions<WcmsImportDbContext> options)
        : base(options)
    {
    }

    public DbSet<ImportedContentEntity> ImportedContent => Set<ImportedContentEntity>();

    public DbSet<OutboxMessageEntity> OutboxMessages => Set<OutboxMessageEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ImportedContentEntity>(entity =>
        {
            entity.ToTable("ImportedContent");
            entity.HasKey(content => content.Id);

            entity.Property(content => content.Id).HasMaxLength(260);
            entity.Property(content => content.SourceSystem).HasMaxLength(100).IsRequired();
            entity.Property(content => content.ExternalId).HasMaxLength(200).IsRequired();
            entity.Property(content => content.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(content => content.Title).HasMaxLength(500).IsRequired();
            entity.Property(content => content.Body).IsRequired();
            entity.Property(content => content.Slug).HasMaxLength(250);
            entity.Property(content => content.SourceUri).HasMaxLength(2_048);
            entity.Property(content => content.MetadataJson).IsRequired();
            entity.Property(content => content.ImportedAtUtc).IsRequired();

            entity.HasIndex(content => new { content.SourceSystem, content.ExternalId })
                .IsUnique();
            entity.HasIndex(content => new { content.ContentType, content.Title });
        });

        modelBuilder.Entity<OutboxMessageEntity>(entity =>
        {
            entity.ToTable("OutboxMessages");
            entity.HasKey(message => message.Id);

            entity.Property(message => message.Id).HasMaxLength(64);
            entity.Property(message => message.Topic).HasMaxLength(250).IsRequired();
            entity.Property(message => message.Key).HasMaxLength(250).IsRequired();
            entity.Property(message => message.EventType).HasMaxLength(250).IsRequired();
            entity.Property(message => message.PayloadJson).IsRequired();
            entity.Property(message => message.HeadersJson).IsRequired();
            entity.Property(message => message.CreatedAtUtc).IsRequired();
            entity.Property(message => message.LastError).HasMaxLength(1_000);

            entity.HasIndex(message => new { message.PublishedAtUtc, message.AttemptCount });
            entity.HasIndex(message => message.CreatedAtUtc);
        });
    }
}
