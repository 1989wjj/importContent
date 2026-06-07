using ContentImport.Modules.WcmsImport.Domain;

namespace ContentImport.Modules.WcmsImport.Abstractions;

public interface IContentRepository
{
    Task UpsertAsync(ContentItem contentItem, CancellationToken cancellationToken);
}
