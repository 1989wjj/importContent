using System.Collections.Concurrent;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Domain;
using ContentImport.Modules.WcmsImport.Features.GetImportedContent;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

public sealed class InMemoryContentStore : IContentRepository, IImportedContentReader
{
    private readonly ConcurrentDictionary<ContentId, ContentItem> _contentItems = new();

    public Task UpsertAsync(ContentItem contentItem, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _contentItems.AddOrUpdate(
            contentItem.Id,
            contentItem,
            (_, _) => contentItem);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyCollection<ImportedContentItem>> ReadImportedContentAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyCollection<ImportedContentItem> content = _contentItems
            .Values
            .OrderBy(item => item.ContentType)
            .ThenBy(item => item.Title)
            .Select(item => new ImportedContentItem(
                item.Id.ToString(),
                item.SourceSystem,
                item.ExternalId,
                item.ContentType,
                item.Title,
                item.Slug,
                item.ImportedAtUtc,
                item.Metadata))
            .ToArray();

        return Task.FromResult(content);
    }
}
