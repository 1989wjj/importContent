namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public sealed class OutboxMessageEntity
{
    public string Id { get; set; } = string.Empty;

    public string Topic { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = string.Empty;

    public string HeadersJson { get; set; } = "{}";

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? PublishedAtUtc { get; set; }

    public DateTimeOffset? LastAttemptAtUtc { get; set; }

    public int AttemptCount { get; set; }

    public string? LastError { get; set; }
}
