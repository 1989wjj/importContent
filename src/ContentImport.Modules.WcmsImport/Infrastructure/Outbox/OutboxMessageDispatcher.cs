using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Common.Diagnostics;
using ContentImport.Modules.WcmsImport.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public sealed class OutboxMessageDispatcher
{
    private readonly IClock _clock;
    private readonly IDbContextFactory<WcmsImportDbContext> _dbContextFactory;
    private readonly ILogger<OutboxMessageDispatcher> _logger;
    private readonly OutboxOptions _options;
    private readonly IOutboxMessagePublisher _publisher;
    private readonly SemaphoreSlim _dispatchLock = new(1, 1);

    public OutboxMessageDispatcher(
        IDbContextFactory<WcmsImportDbContext> dbContextFactory,
        IOutboxMessagePublisher publisher,
        IOptions<OutboxOptions> options,
        IClock clock,
        ILogger<OutboxMessageDispatcher> logger)
    {
        _dbContextFactory = dbContextFactory;
        _publisher = publisher;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        using var activity = WcmsImportDiagnostics.ActivitySource.StartActivity("wcms_import.outbox.dispatch");
        await _dispatchLock.WaitAsync(cancellationToken);

        try
        {
            await using WcmsImportDbContext dbContext =
                await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            OutboxMessageEntity[] pendingMessages = await dbContext.Set<OutboxMessageEntity>()
                .Where(message => message.PublishedAtUtc == null
                    && message.AttemptCount < _options.MaxAttempts)
                .OrderBy(message => message.AttemptCount)
                .ThenBy(message => message.Id)
                .Take(Math.Clamp(_options.BatchSize, 1, 500))
                .ToArrayAsync(cancellationToken);
            var publishedCount = 0;
            activity?.SetTag("outbox.pending_count", pendingMessages.Length);

            foreach (OutboxMessageEntity message in pendingMessages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                message.AttemptCount++;
                message.LastAttemptAtUtc = _clock.UtcNow;

                try
                {
                    await _publisher.PublishAsync(message, cancellationToken);
                    message.PublishedAtUtc = _clock.UtcNow;
                    message.LastError = null;
                    publishedCount++;
                    WcmsImportDiagnostics.OutboxMessagesPublished.Add(
                        1,
                        new KeyValuePair<string, object?>("event_type", message.EventType));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    message.LastError = Truncate(exception.Message, 1_000);
                    WcmsImportDiagnostics.OutboxPublishFailures.Add(
                        1,
                        new KeyValuePair<string, object?>("event_type", message.EventType));

                    _logger.LogWarning(
                        exception,
                        "Failed to publish outbox message {OutboxMessageId}. Attempt {AttemptCount}.",
                        message.Id,
                        message.AttemptCount);
                }
            }

            if (pendingMessages.Length > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            activity?.SetTag("outbox.published_count", publishedCount);

            return publishedCount;
        }
        finally
        {
            _dispatchLock.Release();
        }
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength
            ? value
            : value[..maxLength];
    }
}
