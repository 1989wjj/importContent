using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using MediatR;

namespace ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;

public sealed class StartContentImportFromFileCommandHandler
    : IRequestHandler<StartContentImportFromFileCommand, ImportRunSummary>
{
    private readonly IContentImportService _contentImportService;
    private readonly IUploadedContentFileReader _uploadedContentFileReader;

    public StartContentImportFromFileCommandHandler(
        IContentImportService contentImportService,
        IUploadedContentFileReader uploadedContentFileReader)
    {
        _contentImportService = contentImportService;
        _uploadedContentFileReader = uploadedContentFileReader;
    }

    public Task<ImportRunSummary> Handle(
        StartContentImportFromFileCommand command,
        CancellationToken cancellationToken)
    {
        var request = new ContentImportRequest(
            command.SourceSystem,
            command.MaxDegreeOfParallelism,
            command.FailureReportLimit);

        IAsyncEnumerable<ExternalContentItem> uploadedContent =
            _uploadedContentFileReader.ReadContentAsync(
                command.Content,
                command.FileName,
                cancellationToken);

        return _contentImportService.ImportAsync(
            request,
            uploadedContent,
            cancellationToken);
    }
}
