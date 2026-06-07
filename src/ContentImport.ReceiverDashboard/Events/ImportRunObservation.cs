namespace ContentImport.ReceiverDashboard.Events;

public sealed record ImportRunObservation(
    Guid ImportRunId,
    string SourceSystem,
    int ImportedCount,
    int FailedCount,
    IReadOnlyDictionary<string, int> ImportedByContentType,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    DateTimeOffset ReceivedAtUtc,
    double DurationMilliseconds,
    double ThroughputPerSecond)
{
    public static ImportRunObservation FromEvent(
        ContentImportCompletedEvent notification,
        DateTimeOffset receivedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(notification);

        double durationMilliseconds = Math.Max(
            0,
            (notification.CompletedAtUtc - notification.StartedAtUtc).TotalMilliseconds);
        double durationSeconds = durationMilliseconds / 1000d;
        double throughputPerSecond = durationSeconds <= 0
            ? notification.ImportedCount
            : notification.ImportedCount / durationSeconds;

        return new ImportRunObservation(
            notification.ImportRunId,
            notification.SourceSystem,
            notification.ImportedCount,
            notification.FailedCount,
            notification.ImportedByContentType,
            notification.StartedAtUtc,
            notification.CompletedAtUtc,
            receivedAtUtc,
            durationMilliseconds,
            throughputPerSecond);
    }
}
