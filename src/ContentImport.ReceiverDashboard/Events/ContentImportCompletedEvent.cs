namespace ContentImport.ReceiverDashboard.Events;

public sealed record ContentImportCompletedEvent(
    Guid ImportRunId,
    string SourceSystem,
    int ImportedCount,
    int FailedCount,
    IReadOnlyDictionary<string, int> ImportedByContentType,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc);
