using System.Collections.Concurrent;

namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

internal sealed class ImportStatistics
{
    private readonly ConcurrentDictionary<string, int> _importedByContentType = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<ImportFailure> _sampleFailures = new();
    private readonly int _failureReportLimit;
    private int _capturedFailureCount;
    private int _failedCount;
    private int _importedCount;

    public ImportStatistics(int failureReportLimit)
    {
        _failureReportLimit = failureReportLimit;
    }

    public void RecordImported(string contentType)
    {
        Interlocked.Increment(ref _importedCount);
        _importedByContentType.AddOrUpdate(contentType, 1, (_, current) => current + 1);
    }

    public void RecordFailure(string externalId, Exception exception)
    {
        Interlocked.Increment(ref _failedCount);

        if (Interlocked.Increment(ref _capturedFailureCount) <= _failureReportLimit)
        {
            _sampleFailures.Enqueue(new ImportFailure(externalId, exception.Message));
        }
    }

    public ImportRunSummary ToSummary(
        Guid importRunId,
        string sourceSystem,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc)
    {
        return new ImportRunSummary(
            importRunId,
            sourceSystem,
            Volatile.Read(ref _importedCount),
            Volatile.Read(ref _failedCount),
            _importedByContentType.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase),
            _sampleFailures.ToArray(),
            startedAtUtc,
            completedAtUtc);
    }
}
