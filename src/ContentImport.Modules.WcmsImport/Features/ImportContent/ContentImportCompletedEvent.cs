namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record ContentImportCompletedEvent(
    Guid ImportRunId,
    string SourceSystem,
    int ImportedCount,
    int FailedCount,
    IReadOnlyDictionary<string, int> ImportedByContentType,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc)
{
    public static ContentImportCompletedEvent FromSummary(ImportRunSummary summary)
    {
        return new ContentImportCompletedEvent(
            summary.ImportRunId,
            summary.SourceSystem,
            summary.ImportedCount,
            summary.FailedCount,
            summary.ImportedByContentType,
            summary.StartedAtUtc,
            summary.CompletedAtUtc);
    }
}
