namespace ContentImport.ReceiverDashboard.Events;

public sealed record ReceiverStatusSnapshot(
    bool ConsumerEnabled,
    string Status,
    string BootstrapServers,
    string Topic,
    string GroupId,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? LastMessageReceivedAtUtc,
    string? Detail)
{
    public static ReceiverStatusSnapshot FromOptions(
        bool consumerEnabled,
        string bootstrapServers,
        string topic,
        string groupId)
    {
        return new ReceiverStatusSnapshot(
            consumerEnabled,
            consumerEnabled ? ReceiverConnectionStatus.Starting : ReceiverConnectionStatus.Disabled,
            bootstrapServers,
            topic,
            groupId,
            DateTimeOffset.UtcNow,
            null,
            consumerEnabled
                ? "Kafka receiver is starting."
                : "Kafka receiver is disabled by configuration.");
    }
}
