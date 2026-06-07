using MediatR;

namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record StartContentImportCommand(
    string SourceSystem,
    int MaxDegreeOfParallelism,
    int FailureReportLimit) : IRequest<ImportRunSummary>;
