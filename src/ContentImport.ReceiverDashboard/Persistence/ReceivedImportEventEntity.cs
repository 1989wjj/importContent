namespace ContentImport.ReceiverDashboard.Persistence;

public sealed class ReceivedImportEventEntity
{
    public string ImportRunId { get; set; } = string.Empty;

    public string SourceSystem { get; set; } = string.Empty;

    public int ImportedCount { get; set; }

    public int FailedCount { get; set; }

    public string ImportedByContentTypeJson { get; set; } = "{}";

    public string PayloadJson { get; set; } = string.Empty;

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset CompletedAtUtc { get; set; }

    public DateTimeOffset ReceivedAtUtc { get; set; }

    public DateTimeOffset ProcessedAtUtc { get; set; }

    public double DurationMilliseconds { get; set; }

    public double ThroughputPerSecond { get; set; }
}
