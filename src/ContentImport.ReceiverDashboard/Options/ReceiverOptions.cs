namespace ContentImport.ReceiverDashboard.Options;

public sealed class ReceiverOptions
{
    public const string SectionName = "Receiver";

    public bool ConsumerEnabled { get; init; } = true;

    public string BootstrapServers { get; init; } = "127.0.0.1:9092";

    public string ClientId { get; init; } = "content-import-receiver-dashboard";

    public string GroupId { get; init; } = "content-import-receiver-dashboard";

    public string Topic { get; init; } = "content.import.completed";

    public int RecentRunLimit { get; init; } = 25;

    public int ConnectionProbeTimeoutMilliseconds { get; init; } = 1_000;

    public int RetryDelaySeconds { get; init; } = 5;

    public string SqliteConnectionString { get; init; } =
        "Data Source=App_Data/receiver-dashboard.db;Cache=Shared;Default Timeout=30";
}
