using ContentImport.Modules.WcmsImport.Features.ImportContent;

namespace ContentImport.Modules.WcmsImport.Abstractions;

public interface IExternalContentSource
{
    IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
        ContentImportRequest request,
        CancellationToken cancellationToken);
}
