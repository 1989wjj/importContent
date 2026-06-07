using System.Diagnostics;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Common.Diagnostics;
using ContentImport.Modules.WcmsImport.Domain;
using Microsoft.Extensions.Logging;

namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed class ContentImportService : IContentImportService
{
    private readonly IClock _clock;
    private readonly IExternalContentSource _contentSource;
    private readonly ILogger<ContentImportService> _logger;
    private readonly IContentAvailabilityNotifier _notifier;
    private readonly IContentRepository _repository;

    public ContentImportService(
        IExternalContentSource contentSource,
        IContentRepository repository,
        IContentAvailabilityNotifier notifier,
        IClock clock,
        ILogger<ContentImportService> logger)
    {
        _contentSource = contentSource;
        _repository = repository;
        _notifier = notifier;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ImportRunSummary> ImportAsync(
        ContentImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ImportAsync(
            request,
            _contentSource.ReadContentAsync(request, cancellationToken),
            cancellationToken);
    }

    public async Task<ImportRunSummary> ImportAsync(
        ContentImportRequest request,
        IAsyncEnumerable<ExternalContentItem> content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(content);

        Guid importRunId = Guid.NewGuid();
        DateTimeOffset startedAtUtc = _clock.UtcNow;
        var statistics = new ImportStatistics(request.FailureReportLimit);
        var stopwatch = Stopwatch.StartNew();

        using Activity? activity = WcmsImportDiagnostics.ActivitySource.StartActivity("wcms_import.content.import");
        activity?.SetTag("content_import.run_id", importRunId);
        activity?.SetTag("content_import.source_system", request.SourceSystem);
        activity?.SetTag("content_import.max_parallelism", request.MaxDegreeOfParallelism);
        WcmsImportDiagnostics.ImportsStarted.Add(
            1,
            new KeyValuePair<string, object?>("source_system", request.SourceSystem));

        var parallelOptions = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = request.MaxDegreeOfParallelism
        };

        await Parallel.ForEachAsync(
            content,
            parallelOptions,
            async (externalItem, itemCancellationToken) =>
            {
                await ImportSingleItemAsync(
                    request,
                    externalItem,
                    statistics,
                    itemCancellationToken);
            });

        DateTimeOffset completedAtUtc = _clock.UtcNow;
        ImportRunSummary summary = statistics.ToSummary(
            importRunId,
            request.SourceSystem,
            startedAtUtc,
            completedAtUtc);

        activity?.SetTag("content_import.imported_count", summary.ImportedCount);
        activity?.SetTag("content_import.failed_count", summary.FailedCount);
        WcmsImportDiagnostics.ItemsImported.Add(
            summary.ImportedCount,
            new KeyValuePair<string, object?>("source_system", request.SourceSystem));
        WcmsImportDiagnostics.ItemsFailed.Add(
            summary.FailedCount,
            new KeyValuePair<string, object?>("source_system", request.SourceSystem));

        if (summary.ImportedAnyContent)
        {
            await _notifier.NotifyContentAvailableAsync(
                ContentImportCompletedEvent.FromSummary(summary),
                cancellationToken);
        }

        stopwatch.Stop();
        WcmsImportDiagnostics.ImportDurationMilliseconds.Record(
            stopwatch.Elapsed.TotalMilliseconds,
            new KeyValuePair<string, object?>("source_system", request.SourceSystem));

        _logger.LogInformation(
            "Content import {ImportRunId} completed in {ElapsedMilliseconds} ms. Imported={ImportedCount}, Failed={FailedCount}.",
            importRunId,
            stopwatch.ElapsedMilliseconds,
            summary.ImportedCount,
            summary.FailedCount);

        return summary;
    }

    private async Task ImportSingleItemAsync(
        ContentImportRequest request,
        ExternalContentItem externalItem,
        ImportStatistics statistics,
        CancellationToken cancellationToken)
    {
        try
        {
            ContentItem contentItem = ContentItem.ImportedFrom(
                request.SourceSystem,
                externalItem.ExternalId,
                externalItem.ContentType,
                externalItem.Title,
                externalItem.Body,
                externalItem.Slug,
                externalItem.SourceUri,
                externalItem.Metadata,
                _clock.UtcNow);

            await _repository.UpsertAsync(contentItem, cancellationToken);
            statistics.RecordImported(contentItem.ContentType);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            string externalId = string.IsNullOrWhiteSpace(externalItem.ExternalId)
                ? "<missing>"
                : externalItem.ExternalId;

            statistics.RecordFailure(externalId, exception);

            _logger.LogWarning(
                exception,
                "Failed to import content item {ExternalId} from {SourceSystem}.",
                externalId,
                request.SourceSystem);
        }
    }
}
