namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public interface IOutboxMessagePublisher
{
    Task PublishAsync(
        OutboxMessageEntity message,
        CancellationToken cancellationToken);
}
