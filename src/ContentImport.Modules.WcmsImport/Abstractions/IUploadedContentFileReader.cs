using ContentImport.Modules.WcmsImport.Features.ImportContent;

namespace ContentImport.Modules.WcmsImport.Abstractions;

public interface IUploadedContentFileReader
{
    IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
        Stream fileContent,
        string fileName,
        CancellationToken cancellationToken);
}
