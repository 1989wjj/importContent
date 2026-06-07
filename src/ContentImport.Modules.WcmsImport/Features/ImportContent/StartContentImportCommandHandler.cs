using MediatR;

namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed class StartContentImportCommandHandler
    : IRequestHandler<StartContentImportCommand, ImportRunSummary>
{
    private readonly IContentImportService _contentImportService;

    public StartContentImportCommandHandler(IContentImportService contentImportService)
    {
        _contentImportService = contentImportService;
    }

    public Task<ImportRunSummary> Handle(
        StartContentImportCommand command,
        CancellationToken cancellationToken)
    {
        var request = new ContentImportRequest(
            command.SourceSystem,
            command.MaxDegreeOfParallelism,
            command.FailureReportLimit);

        return _contentImportService.ImportAsync(request, cancellationToken);
    }
}
