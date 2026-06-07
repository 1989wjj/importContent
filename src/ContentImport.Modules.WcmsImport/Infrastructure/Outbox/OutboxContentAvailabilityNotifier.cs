using System.Text.Json;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Common.Diagnostics;
using ContentImport.Modules.WcmsImport.Common.Time;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Infrastructure.Kafka;
using ContentImport.Modules.WcmsImport.Infrastructure.Persistence;
using ContentImport.Modules.WcmsImport.Infrastructure.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public sealed class OutboxContentAvailabilityNotifier : IContentAvailabilityNotifier
{
    private readonly IClock _clock;
    private readonly IDbContextFactory<WcmsImportDbContext> _dbContextFactory;
    private readonly KafkaOptions _kafkaOptions;
    private readonly ILogger<OutboxContentAvailabilityNotifier> _logger;

    public OutboxContentAvailabilityNotifier(
        IDbContextFactory<WcmsImportDbContext> dbContextFactory,
        IOptions<KafkaOptions> kafkaOptions,
        IClock clock,
        ILogger<OutboxContentAvailabilityNotifier> logger)
    {
        _dbContextFactory = dbContextFactory;
        _kafkaOptions = kafkaOptions.Value;
        _clock = clock;
        _logger = logger;
    }

    public async Task NotifyContentAvailableAsync(
        ContentImportCompletedEvent notification,
        CancellationToken cancellationToken)
    {
        using var activity = WcmsImportDiagnostics.ActivitySource.StartActivity("wcms_import.outbox.store");
        activity?.SetTag("content_import.run_id", notification.ImportRunId);
        activity?.SetTag("messaging.destination.name", _kafkaOptions.Topic);

        if (!_kafkaOptions.Enabled)
        {
            _logger.LogInformation(
                "Kafka publishing is disabled. Import {ImportRunId} was not added to the outbox.",
                notification.ImportRunId);

            return;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["event-type"] = nameof(ContentImportCompletedEvent),
            ["source-system"] = notification.SourceSystem
        };

        var message = new OutboxMessageEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            Topic = _kafkaOptions.Topic,
            Key = notification.ImportRunId.ToString("N"),
            EventType = nameof(ContentImportCompletedEvent),
            PayloadJson = JsonSerializer.Serialize(notification, JsonDefaults.Options),
            HeadersJson = JsonSerializer.Serialize(headers, JsonDefaults.Options),
            CreatedAtUtc = _clock.UtcNow
        };

        await using WcmsImportDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.Set<OutboxMessageEntity>().Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Stored import availability event {ImportRunId} in the outbox message {OutboxMessageId}.",
            notification.ImportRunId,
            message.Id);

        WcmsImportDiagnostics.OutboxMessagesStored.Add(
            1,
            new KeyValuePair<string, object?>("event_type", message.EventType));
    }
}
