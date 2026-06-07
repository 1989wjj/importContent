namespace ContentImport.Modules.WcmsImport.Infrastructure.Kafka;

public sealed class KafkaOptions
{
    public const string SectionName = "Kafka";

    public bool Enabled { get; init; } = true;

    public string BootstrapServers { get; init; } = "127.0.0.1:9092";

    public string ClientId { get; init; } = "content-import-demo";

    public string Topic { get; init; } = "content.import.completed";
}
