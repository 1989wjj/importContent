using System.Net.Sockets;
using System.Text.Json;
using Confluent.Kafka;
using ContentImport.ReceiverDashboard.Diagnostics;
using ContentImport.ReceiverDashboard.Events;
using ContentImport.ReceiverDashboard.Options;
using Microsoft.Extensions.Options;

namespace ContentImport.ReceiverDashboard.Services;

public sealed class KafkaImportEventReceiver : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ILogger<KafkaImportEventReceiver> _logger;
    private readonly ReceiverOptions _options;
    private readonly ImportPerformanceStore _store;

    public KafkaImportEventReceiver(
        IOptions<ReceiverOptions> options,
        ImportPerformanceStore store,
        ILogger<KafkaImportEventReceiver> logger)
    {
        _options = options.Value;
        _store = store;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.ConsumerEnabled)
        {
            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Disabled,
                "Kafka receiver is disabled by configuration.");
            _logger.LogInformation("Kafka receiver is disabled by configuration.");
            return;
        }

        _store.ReportReceiverStatus(
            ReceiverConnectionStatus.Starting,
            $"Preparing to consume topic '{_options.Topic}'.");

        _logger.LogInformation(
            "Receiver dashboard will consume Kafka topic {Topic} as group {GroupId}.",
            _options.Topic,
            _options.GroupId);

        while (!stoppingToken.IsCancellationRequested)
        {
            bool kafkaIsReachable = await WaitForKafkaAsync(stoppingToken);

            if (!kafkaIsReachable)
            {
                return;
            }

            await RunConsumerAsync(stoppingToken);

            if (!stoppingToken.IsCancellationRequested)
            {
                _store.ReportReceiverStatus(
                    ReceiverConnectionStatus.Reconnecting,
                    "Kafka consumer loop ended. Retrying connection.");
                await Task.Delay(GetRetryDelay(), stoppingToken);
            }
        }

        _store.ReportReceiverStatus(
            ReceiverConnectionStatus.Stopped,
            "Kafka receiver stopped.");
    }

    private async Task RunConsumerAsync(CancellationToken stoppingToken)
    {
        IConsumer<string, string>? consumer = null;

        try
        {
            ConsumerConfig config = CreateConsumerConfig();
            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Connecting,
                $"Creating Kafka consumer for '{_options.BootstrapServers}'.");

            consumer = new ConsumerBuilder<string, string>(config)
                .SetErrorHandler((_, error) => LogKafkaTransportError(error))
                .Build();
            consumer.Subscribe(_options.Topic);

            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Connected,
                $"Subscribed to topic '{_options.Topic}'.");

            _logger.LogInformation(
                "Receiver dashboard subscribed to Kafka topic {Topic}.",
                _options.Topic);

            while (!stoppingToken.IsCancellationRequested)
            {
                await ConsumeNextMessageAsync(consumer, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (KafkaException exception)
        {
            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Reconnecting,
                $"Kafka disconnected: {exception.Error.Reason}");

            _logger.LogWarning(
                exception,
                "Kafka receiver disconnected. The dashboard remains available and will retry.");
        }
        finally
        {
            TryCloseConsumer(consumer);
        }
    }

    private async Task ConsumeNextMessageAsync(
        IConsumer<string, string> consumer,
        CancellationToken stoppingToken)
    {
        try
        {
            ConsumeResult<string, string>? result = consumer.Consume(stoppingToken);

            if (result?.Message?.Value is null)
            {
                return;
            }

            using var activity = ReceiverDashboardDiagnostics.ActivitySource.StartActivity(
                "content_import.receiver.consume");
            activity?.SetTag("messaging.system", "kafka");
            activity?.SetTag("messaging.destination.name", result.Topic);
            activity?.SetTag("messaging.kafka.partition", result.Partition.Value);
            activity?.SetTag("messaging.kafka.offset", result.Offset.Value);

            ContentImportCompletedEvent? notification =
                JsonSerializer.Deserialize<ContentImportCompletedEvent>(
                    result.Message.Value,
                    JsonOptions);

            if (notification is null)
            {
                ReceiverDashboardDiagnostics.ReceiverErrors.Add(
                    1,
                    new KeyValuePair<string, object?>("error_type", "empty_payload"));

                _logger.LogWarning(
                    "Skipping Kafka message at {TopicPartitionOffset} because payload was empty.",
                    result.TopicPartitionOffset);
                return;
            }

            bool accepted = _store.TryRecord(notification, DateTimeOffset.UtcNow, out ImportRunObservation observation);
            activity?.SetTag("content_import.run_id", observation.ImportRunId);
            activity?.SetTag("content_import.source_system", observation.SourceSystem);
            activity?.SetTag("content_import.receiver.accepted", accepted);

            if (accepted)
            {
                consumer.Commit(result);

                _logger.LogInformation(
                    "Recorded import event {ImportRunId}. Imported={ImportedCount}, Failed={FailedCount}.",
                    observation.ImportRunId,
                    observation.ImportedCount,
                    observation.FailedCount);
            }
            else
            {
                consumer.Commit(result);

                _logger.LogInformation(
                    "Ignored duplicate import event {ImportRunId} from Kafka.",
                    observation.ImportRunId);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (ConsumeException exception)
        {
            ReceiverDashboardDiagnostics.ReceiverErrors.Add(
                1,
                new KeyValuePair<string, object?>("error_type", "consume"));

            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Reconnecting,
                $"Kafka consume failed: {exception.Error.Reason}");

            _logger.LogWarning(
                exception,
                "Kafka consume failed. The receiver will retry.");
            await Task.Delay(GetRetryDelay(), stoppingToken);
        }
        catch (KafkaException exception)
        {
            ReceiverDashboardDiagnostics.ReceiverErrors.Add(
                1,
                new KeyValuePair<string, object?>("error_type", "kafka"));

            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Reconnecting,
                $"Kafka receiver error: {exception.Error.Reason}");

            _logger.LogWarning(
                exception,
                "Kafka receiver error. The receiver will retry.");
            await Task.Delay(GetRetryDelay(), stoppingToken);
        }
        catch (JsonException exception)
        {
            ReceiverDashboardDiagnostics.ReceiverErrors.Add(
                1,
                new KeyValuePair<string, object?>("error_type", "json"));

            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Connected,
                "Kafka event was received but could not be parsed.");

            _logger.LogWarning(
                exception,
                "Kafka message could not be deserialized as a content import event.");
        }
    }

    private ConsumerConfig CreateConsumerConfig()
    {
        return new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            ClientId = _options.ClientId,
            GroupId = _options.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            AllowAutoCreateTopics = true,
            SocketConnectionSetupTimeoutMs = Math.Clamp(_options.ConnectionProbeTimeoutMilliseconds, 500, 30_000),
            LogConnectionClose = false
        };
    }

    private async Task<bool> WaitForKafkaAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.WaitingForKafka,
                $"Waiting for Kafka broker '{_options.BootstrapServers}'.");

            if (await CanReachAnyBootstrapServerAsync(stoppingToken))
            {
                _store.ReportReceiverStatus(
                    ReceiverConnectionStatus.Connecting,
                    $"Kafka broker '{_options.BootstrapServers}' is reachable.");

                return true;
            }

            _logger.LogWarning(
                "Kafka bootstrap server {BootstrapServers} is not reachable yet. Dashboard remains available at /dashboard.",
                _options.BootstrapServers);

            await Task.Delay(GetRetryDelay(), stoppingToken);
        }

        return false;
    }

    private async Task<bool> CanReachAnyBootstrapServerAsync(CancellationToken stoppingToken)
    {
        foreach ((string host, int port) in ParseBootstrapServers(_options.BootstrapServers))
        {
            try
            {
                using var client = new TcpClient();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                timeout.CancelAfter(GetConnectionProbeTimeout());

                await client.ConnectAsync(host, port, timeout.Token);

                return true;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException exception)
            {
                _logger.LogDebug(
                    exception,
                    "Kafka bootstrap endpoint {Host}:{Port} did not respond before the probe timeout.",
                    host,
                    port);
            }
            catch (Exception exception) when (exception is SocketException or TimeoutException or InvalidOperationException)
            {
                _logger.LogDebug(
                    exception,
                    "Kafka bootstrap endpoint {Host}:{Port} did not accept a connection.",
                    host,
                    port);
            }
        }

        return false;
    }

    private static IEnumerable<(string Host, int Port)> ParseBootstrapServers(string bootstrapServers)
    {
        foreach (string rawEndpoint in bootstrapServers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string endpoint = rawEndpoint;

            if (endpoint.Contains("://", StringComparison.Ordinal))
            {
                endpoint = new Uri(endpoint).Authority;
            }

            int portSeparator = endpoint.LastIndexOf(':');

            if (portSeparator <= 0 || portSeparator == endpoint.Length - 1)
            {
                continue;
            }

            string host = endpoint[..portSeparator].Trim('[', ']');

            if (int.TryParse(endpoint[(portSeparator + 1)..], out int port))
            {
                yield return (host, port);
            }
        }
    }

    private void LogKafkaTransportError(Error error)
    {
        if (error.IsFatal)
        {
            _store.ReportReceiverStatus(
                ReceiverConnectionStatus.Error,
                $"Kafka fatal transport error: {error.Reason}");

            _logger.LogError(
                "Kafka receiver fatal transport error: {Reason}.",
                error.Reason);
            return;
        }

        _logger.LogDebug(
            "Kafka receiver transport status: {Reason}.",
            error.Reason);
    }

    private void TryCloseConsumer(IConsumer<string, string>? consumer)
    {
        if (consumer is null)
        {
            return;
        }

        try
        {
            consumer.Close();
        }
        catch (KafkaException exception)
        {
            _logger.LogDebug(
                exception,
                "Kafka consumer close failed while the receiver was stopping.");
        }
        finally
        {
            consumer.Dispose();
        }
    }

    private TimeSpan GetConnectionProbeTimeout()
    {
        return TimeSpan.FromMilliseconds(Math.Clamp(_options.ConnectionProbeTimeoutMilliseconds, 250, 30_000));
    }

    private TimeSpan GetRetryDelay()
    {
        return TimeSpan.FromSeconds(Math.Clamp(_options.RetryDelaySeconds, 1, 300));
    }
}
