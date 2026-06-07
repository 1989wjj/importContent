namespace ContentImport.ReceiverDashboard.Events;

public sealed record ImportPerformanceSnapshot(
    DateTimeOffset? LastUpdatedUtc,
    int TotalRuns,
    int TotalImportedCount,
    int TotalFailedCount,
    double SuccessRatePercent,
    double AverageImportedPerRun,
    double AverageDurationMilliseconds,
    double AverageThroughputPerSecond,
    double MaxDurationMilliseconds,
    IReadOnlyDictionary<string, int> ImportedBySourceSystem,
    IReadOnlyDictionary<string, int> ImportedByContentType,
    IReadOnlyCollection<ImportRunObservation> RecentRuns,
    ReceiverStatusSnapshot ReceiverStatus)
{
    public static ImportPerformanceSnapshot Empty { get; } = new(
        null,
        0,
        0,
        0,
        100,
        0,
        0,
        0,
        0,
        new Dictionary<string, int>(),
        new Dictionary<string, int>(),
        [],
        ReceiverStatusSnapshot.FromOptions(
            consumerEnabled: true,
            bootstrapServers: "127.0.0.1:9092",
            topic: "content.import.completed",
            groupId: "content-import-receiver-dashboard"));
}
