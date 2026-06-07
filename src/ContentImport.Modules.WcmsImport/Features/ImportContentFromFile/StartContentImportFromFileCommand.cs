using ContentImport.Modules.WcmsImport.Features.ImportContent;
using MediatR;

namespace ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;

public sealed record StartContentImportFromFileCommand(
    string SourceSystem,
    int MaxDegreeOfParallelism,
    int FailureReportLimit,
    string FileName,
    string ContentType,
    long FileLength,
    Stream Content) : IRequest<ImportRunSummary>;
