namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record StartImportRequest(
    string SourceSystem = ContentImportDefaults.SourceSystem,
    int MaxDegreeOfParallelism = ContentImportDefaults.MaxDegreeOfParallelism,
    int FailureReportLimit = ContentImportDefaults.FailureReportLimit);
