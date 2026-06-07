using System.Text.Json;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Domain;
using ContentImport.Modules.WcmsImport.Features.GetImportedContent;
using ContentImport.Modules.WcmsImport.Infrastructure.Serialization;
using Microsoft.EntityFrameworkCore;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

public sealed class SqliteContentStore : IContentRepository, IImportedContentReader
{
    private readonly IDbContextFactory<WcmsImportDbContext> _dbContextFactory;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SqliteContentStore(IDbContextFactory<WcmsImportDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task UpsertAsync(ContentItem contentItem, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            await using WcmsImportDbContext dbContext =
                await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            string id = contentItem.Id.ToString();
            ImportedContentEntity? entity =
                await dbContext.ImportedContent.FindAsync(new object[] { id }, cancellationToken);

            if (entity is null)
            {
                dbContext.ImportedContent.Add(ToEntity(contentItem));
            }
            else
            {
                UpdateEntity(entity, contentItem);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<IReadOnlyCollection<ImportedContentItem>> ReadImportedContentAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await using WcmsImportDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        ImportedContentEntity[] entities = await dbContext.ImportedContent
            .AsNoTracking()
            .OrderBy(item => item.ContentType)
            .ThenBy(item => item.Title)
            .ToArrayAsync(cancellationToken);

        return entities
            .Select(ToResponse)
            .ToArray();
    }

    private static ImportedContentEntity ToEntity(ContentItem contentItem)
    {
        var entity = new ImportedContentEntity();
        UpdateEntity(entity, contentItem);

        return entity;
    }

    private static void UpdateEntity(
        ImportedContentEntity entity,
        ContentItem contentItem)
    {
        entity.Id = contentItem.Id.ToString();
        entity.SourceSystem = contentItem.SourceSystem;
        entity.ExternalId = contentItem.ExternalId;
        entity.ContentType = contentItem.ContentType;
        entity.Title = contentItem.Title;
        entity.Body = contentItem.Body;
        entity.Slug = contentItem.Slug;
        entity.SourceUri = contentItem.SourceUri?.ToString();
        entity.MetadataJson = JsonSerializer.Serialize(contentItem.Metadata, JsonDefaults.Options);
        entity.ImportedAtUtc = contentItem.ImportedAtUtc;
    }

    private static ImportedContentItem ToResponse(ImportedContentEntity entity)
    {
        return new ImportedContentItem(
            entity.Id,
            entity.SourceSystem,
            entity.ExternalId,
            entity.ContentType,
            entity.Title,
            entity.Slug,
            entity.ImportedAtUtc,
            DeserializeMetadata(entity.MetadataJson));
    }

    private static IReadOnlyDictionary<string, string> DeserializeMetadata(string metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(
                metadataJson,
                JsonDefaults.Options)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }
}
