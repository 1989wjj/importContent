using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using Microsoft.Extensions.Logging;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public sealed class DisabledContentAvailabilityNotifier : IContentAvailabilityNotifier
{
    private readonly ILogger<DisabledContentAvailabilityNotifier> _logger;

    public DisabledContentAvailabilityNotifier(ILogger<DisabledContentAvailabilityNotifier> logger)
    {
        _logger = logger;
    }

    public Task NotifyContentAvailableAsync(
        ContentImportCompletedEvent notification,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Import {ImportRunId} completed without integration-event publishing because SQLite outbox persistence is disabled.",
            notification.ImportRunId);

        return Task.CompletedTask;
    }
}
