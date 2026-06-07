using ContentImport.Modules.WcmsImport.Infrastructure.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public sealed class OutboxDispatcherHostedService : BackgroundService
{
    private readonly OutboxMessageDispatcher _dispatcher;
    private readonly KafkaOptions _kafkaOptions;
    private readonly ILogger<OutboxDispatcherHostedService> _logger;
    private readonly OutboxOptions _outboxOptions;

    public OutboxDispatcherHostedService(
        OutboxMessageDispatcher dispatcher,
        IOptions<OutboxOptions> outboxOptions,
        IOptions<KafkaOptions> kafkaOptions,
        ILogger<OutboxDispatcherHostedService> logger)
    {
        _dispatcher = dispatcher;
        _outboxOptions = outboxOptions.Value;
        _kafkaOptions = kafkaOptions.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_kafkaOptions.Enabled)
        {
            _logger.LogInformation("Outbox dispatcher is disabled because Kafka publishing is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            int publishedCount = await _dispatcher.DispatchPendingAsync(stoppingToken);

            if (publishedCount > 0)
            {
                _logger.LogInformation(
                    "Published {PublishedCount} outbox message(s).",
                    publishedCount);
            }

            await Task.Delay(GetPollInterval(), stoppingToken);
        }
    }

    private TimeSpan GetPollInterval()
    {
        return TimeSpan.FromSeconds(Math.Clamp(_outboxOptions.PollIntervalSeconds, 1, 300));
    }
}
