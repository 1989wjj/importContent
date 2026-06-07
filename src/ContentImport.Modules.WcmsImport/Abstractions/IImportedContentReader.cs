using ContentImport.Modules.WcmsImport.Features.GetImportedContent;

namespace ContentImport.Modules.WcmsImport.Abstractions;

public interface IImportedContentReader
{
    Task<IReadOnlyCollection<ImportedContentItem>> ReadImportedContentAsync(
        CancellationToken cancellationToken);
}
