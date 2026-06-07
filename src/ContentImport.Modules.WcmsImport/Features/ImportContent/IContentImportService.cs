namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public interface IContentImportService
{
    Task<ImportRunSummary> ImportAsync(
        ContentImportRequest request,
        CancellationToken cancellationToken = default);

    Task<ImportRunSummary> ImportAsync(
        ContentImportRequest request,
        IAsyncEnumerable<ExternalContentItem> content,
        CancellationToken cancellationToken = default);
}
