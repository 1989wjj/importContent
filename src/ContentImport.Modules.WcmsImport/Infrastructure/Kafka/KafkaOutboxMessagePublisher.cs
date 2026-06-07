using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using ContentImport.Modules.WcmsImport.Infrastructure.Outbox;
using ContentImport.Modules.WcmsImport.Infrastructure.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Kafka;

public sealed class KafkaOutboxMessagePublisher : IOutboxMessagePublisher, IDisposable
{
    private const int DemoMessageTimeoutMilliseconds = 5_000;
    private readonly ILogger<KafkaOutboxMessagePublisher> _logger;
    private readonly KafkaOptions _options;
    private readonly IProducer<string, string> _producer;

    public KafkaOutboxMessagePublisher(
        IOptions<KafkaOptions> options,
        ILogger<KafkaOutboxMessagePublisher> logger)
    {
        _options = options.Value;
        _logger = logger;

        var producerConfig = new ProducerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            ClientId = _options.ClientId,
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageTimeoutMs = DemoMessageTimeoutMilliseconds,
            RequestTimeoutMs = DemoMessageTimeoutMilliseconds,
            SocketTimeoutMs = DemoMessageTimeoutMilliseconds,
            LogConnectionClose = false
        };

        _producer = new ProducerBuilder<string, string>(producerConfig)
            .SetErrorHandler((_, error) => LogKafkaTransportError(error))
            .Build();
    }

    public async Task PublishAsync(
        OutboxMessageEntity message,
        CancellationToken cancellationToken)
    {
        var kafkaMessage = new Message<string, string>
        {
            Key = message.Key,
            Value = message.PayloadJson,
            Headers = ToKafkaHeaders(message.HeadersJson)
        };

        DeliveryResult<string, string> result = await _producer.ProduceAsync(
            message.Topic,
            kafkaMessage,
            cancellationToken);

        _logger.LogInformation(
            "Published outbox message {OutboxMessageId} to {TopicPartitionOffset}.",
            message.Id,
            result.TopicPartitionOffset);
    }

    public void Dispose()
    {
        _producer.Dispose();
    }

    private static Headers ToKafkaHeaders(string headersJson)
    {
        var headers = new Headers();
        Dictionary<string, string>? values = JsonSerializer.Deserialize<Dictionary<string, string>>(
            headersJson,
            JsonDefaults.Options);

        if (values is null)
        {
            return headers;
        }

        foreach ((string key, string value) in values)
        {
            headers.Add(key, Encoding.UTF8.GetBytes(value));
        }

        return headers;
    }

    private void LogKafkaTransportError(Error error)
    {
        if (error.IsFatal)
        {
            _logger.LogError(
                "Kafka producer fatal transport error: {Reason}.",
                error.Reason);
            return;
        }

        _logger.LogDebug(
            "Kafka producer transport status: {Reason}.",
            error.Reason);
    }
}
