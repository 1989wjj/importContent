namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record ImportRunSummary(
    Guid ImportRunId,
    string SourceSystem,
    int ImportedCount,
    int FailedCount,
    IReadOnlyDictionary<string, int> ImportedByContentType,
    IReadOnlyCollection<ImportFailure> SampleFailures,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc)
{
    public bool ImportedAnyContent => ImportedCount > 0;

    public bool HasFailures => FailedCount > 0;
}
