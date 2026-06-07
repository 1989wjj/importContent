using System.Collections.Concurrent;
using System.Text.Json;
using ContentImport.ReceiverDashboard.Diagnostics;
using ContentImport.ReceiverDashboard.Events;
using ContentImport.ReceiverDashboard.Options;
using ContentImport.ReceiverDashboard.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContentImport.ReceiverDashboard.Services;

public sealed class ImportPerformanceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, ImportRunObservation> _observedRuns = new();
    private readonly ConcurrentDictionary<string, int> _importedByContentType = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _importedBySourceSystem = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<ImportRunObservation> _recentRuns = new();
    private readonly IDbContextFactory<ReceiverDashboardDbContext>? _dbContextFactory;
    private readonly SemaphoreSlim _persistenceLock = new(1, 1);
    private readonly object _receiverStatusLock = new();
    private readonly int _recentRunLimit;
    private ReceiverStatusSnapshot _receiverStatus;
    private long _lastUpdatedUtcTicks;
    private long _maxDurationMilliseconds;
    private long _totalDurationMilliseconds;
    private int _totalFailedCount;
    private int _totalImportedCount;
    private int _totalRuns;

    public ImportPerformanceStore(
        IOptions<ReceiverOptions> options,
        IDbContextFactory<ReceiverDashboardDbContext>? dbContextFactory = null)
        : this(options.Value, dbContextFactory)
    {
    }

    public ImportPerformanceStore(int recentRunLimit = 25)
        : this(new ReceiverOptions { RecentRunLimit = recentRunLimit })
    {
    }

    public ImportPerformanceStore(
        ReceiverOptions options,
        IDbContextFactory<ReceiverDashboardDbContext>? dbContextFactory = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _dbContextFactory = dbContextFactory;
        _recentRunLimit = Math.Clamp(options.RecentRunLimit, 1, 500);
        _receiverStatus = ReceiverStatusSnapshot.FromOptions(
            options.ConsumerEnabled,
            options.BootstrapServers,
            options.Topic,
            options.GroupId);
    }

    public bool TryRecord(
        ContentImportCompletedEvent notification,
        DateTimeOffset receivedAtUtc,
        out ImportRunObservation observation)
    {
        observation = ImportRunObservation.FromEvent(notification, receivedAtUtc);

        MarkKafkaMessageReceived(receivedAtUtc);

        if (!_observedRuns.TryAdd(observation.ImportRunId, observation))
        {
            observation = _observedRuns[observation.ImportRunId];
            ReceiverDashboardDiagnostics.DuplicateEventsIgnored.Add(
                1,
                new KeyValuePair<string, object?>("source_system", observation.SourceSystem));
            return false;
        }

        ImportRunObservation recordedObservation = observation;

        if (!TryPersistObservation(recordedObservation, notification))
        {
            _observedRuns.TryRemove(recordedObservation.ImportRunId, out _);
            return false;
        }

        ApplyObservation(recordedObservation);
        ReceiverDashboardDiagnostics.EventsConsumed.Add(
            1,
            new KeyValuePair<string, object?>("source_system", observation.SourceSystem));
        ReceiverDashboardDiagnostics.EventProcessingLatencyMilliseconds.Record(
            Math.Max(0, (receivedAtUtc - notification.CompletedAtUtc).TotalMilliseconds),
            new KeyValuePair<string, object?>("source_system", observation.SourceSystem));

        return true;
    }

    public async Task<int> LoadPersistedRunsAsync(CancellationToken cancellationToken)
    {
        if (_dbContextFactory is null)
        {
            return 0;
        }

        await using ReceiverDashboardDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        ReceivedImportEventEntity[] persistedEvents = await dbContext.ReceivedImportEvents
            .AsNoTracking()
            .ToArrayAsync(cancellationToken);
        var loadedCount = 0;

        foreach (ReceivedImportEventEntity persistedEvent in persistedEvents.OrderBy(importEvent => importEvent.ReceivedAtUtc))
        {
            ImportRunObservation observation = ToObservation(persistedEvent);

            if (_observedRuns.TryAdd(observation.ImportRunId, observation))
            {
                ApplyObservation(observation);
                loadedCount++;
            }
        }

        return loadedCount;
    }

    public ImportPerformanceSnapshot ReadSnapshot()
    {
        ReceiverStatusSnapshot receiverStatus = ReadReceiverStatus();
        int totalRuns = Volatile.Read(ref _totalRuns);

        if (totalRuns == 0)
        {
            return new ImportPerformanceSnapshot(
                null,
                0,
                0,
                0,
                100,
                0,
                0,
                0,
                0,
                new Dictionary<string, int>(),
                new Dictionary<string, int>(),
                [],
                receiverStatus);
        }

        int totalImported = Volatile.Read(ref _totalImportedCount);
        int totalFailed = Volatile.Read(ref _totalFailedCount);
        long totalDurationMilliseconds = Volatile.Read(ref _totalDurationMilliseconds);
        long lastUpdatedTicks = Volatile.Read(ref _lastUpdatedUtcTicks);
        double totalItems = totalImported + totalFailed;
        double successRatePercent = totalItems <= 0 ? 100 : totalImported / totalItems * 100d;
        double averageDurationMilliseconds = totalDurationMilliseconds / (double)totalRuns;
        double averageThroughputPerSecond = totalDurationMilliseconds <= 0
            ? totalImported
            : totalImported / (totalDurationMilliseconds / 1000d);

        return new ImportPerformanceSnapshot(
            lastUpdatedTicks == 0 ? null : new DateTimeOffset(lastUpdatedTicks, TimeSpan.Zero),
            totalRuns,
            totalImported,
            totalFailed,
            Math.Round(successRatePercent, 2),
            Math.Round(totalImported / (double)totalRuns, 2),
            Math.Round(averageDurationMilliseconds, 2),
            Math.Round(averageThroughputPerSecond, 2),
            Volatile.Read(ref _maxDurationMilliseconds),
            _importedBySourceSystem.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase),
            _importedByContentType.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase),
            _recentRuns
                .ToArray()
                .OrderByDescending(run => run.ReceivedAtUtc)
                .Take(_recentRunLimit)
                .ToArray(),
            receiverStatus);
    }

    public ReceiverStatusSnapshot ReadReceiverStatus()
    {
        lock (_receiverStatusLock)
        {
            return _receiverStatus;
        }
    }

    public void ReportReceiverStatus(
        string status,
        string? detail = null,
        DateTimeOffset? updatedAtUtc = null)
    {
        lock (_receiverStatusLock)
        {
            _receiverStatus = _receiverStatus with
            {
                Status = status,
                Detail = detail,
                UpdatedAtUtc = updatedAtUtc ?? DateTimeOffset.UtcNow
            };
        }
    }

    private void MarkKafkaMessageReceived(DateTimeOffset receivedAtUtc)
    {
        lock (_receiverStatusLock)
        {
            _receiverStatus = _receiverStatus with
            {
                Status = ReceiverConnectionStatus.Connected,
                Detail = "Kafka event received.",
                UpdatedAtUtc = receivedAtUtc,
                LastMessageReceivedAtUtc = receivedAtUtc
            };
        }
    }

    private void ApplyObservation(ImportRunObservation observation)
    {
        int importedCount = observation.ImportedCount;

        _recentRuns.Enqueue(observation);
        TrimRecentRuns();

        Interlocked.Increment(ref _totalRuns);
        Interlocked.Add(ref _totalImportedCount, importedCount);
        Interlocked.Add(ref _totalFailedCount, observation.FailedCount);
        Interlocked.Add(ref _totalDurationMilliseconds, Convert.ToInt64(observation.DurationMilliseconds));
        TrackMaxDuration(Convert.ToInt64(observation.DurationMilliseconds));

        _importedBySourceSystem.AddOrUpdate(
            observation.SourceSystem,
            importedCount,
            (_, current) => current + importedCount);

        foreach ((string contentType, int count) in observation.ImportedByContentType)
        {
            _importedByContentType.AddOrUpdate(contentType, count, (_, current) => current + count);
        }

        Volatile.Write(ref _lastUpdatedUtcTicks, observation.ReceivedAtUtc.UtcTicks);
    }

    private bool TryPersistObservation(
        ImportRunObservation observation,
        ContentImportCompletedEvent notification)
    {
        if (_dbContextFactory is null)
        {
            return true;
        }

        _persistenceLock.Wait();

        try
        {
            using ReceiverDashboardDbContext dbContext = _dbContextFactory.CreateDbContext();
            string importRunId = observation.ImportRunId.ToString("D");
            bool alreadyPersisted = dbContext.ReceivedImportEvents
                .Any(importEvent => importEvent.ImportRunId == importRunId);

            if (alreadyPersisted)
            {
                return false;
            }

            dbContext.ReceivedImportEvents.Add(ToEntity(observation, notification));
            dbContext.SaveChanges();

            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
        finally
        {
            _persistenceLock.Release();
        }
    }

    private static ReceivedImportEventEntity ToEntity(
        ImportRunObservation observation,
        ContentImportCompletedEvent notification)
    {
        return new ReceivedImportEventEntity
        {
            ImportRunId = observation.ImportRunId.ToString("D"),
            SourceSystem = observation.SourceSystem,
            ImportedCount = observation.ImportedCount,
            FailedCount = observation.FailedCount,
            ImportedByContentTypeJson = JsonSerializer.Serialize(
                observation.ImportedByContentType,
                JsonOptions),
            PayloadJson = JsonSerializer.Serialize(notification, JsonOptions),
            StartedAtUtc = observation.StartedAtUtc,
            CompletedAtUtc = observation.CompletedAtUtc,
            ReceivedAtUtc = observation.ReceivedAtUtc,
            ProcessedAtUtc = observation.ReceivedAtUtc,
            DurationMilliseconds = observation.DurationMilliseconds,
            ThroughputPerSecond = observation.ThroughputPerSecond
        };
    }

    private static ImportRunObservation ToObservation(ReceivedImportEventEntity entity)
    {
        return new ImportRunObservation(
            Guid.Parse(entity.ImportRunId),
            entity.SourceSystem,
            entity.ImportedCount,
            entity.FailedCount,
            DeserializeImportedByContentType(entity.ImportedByContentTypeJson),
            entity.StartedAtUtc,
            entity.CompletedAtUtc,
            entity.ReceivedAtUtc,
            entity.DurationMilliseconds,
            entity.ThroughputPerSecond);
    }

    private static IReadOnlyDictionary<string, int> DeserializeImportedByContentType(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        return JsonSerializer.Deserialize<Dictionary<string, int>>(
                json,
                JsonOptions)
            ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    private void TrimRecentRuns()
    {
        while (_recentRuns.Count > _recentRunLimit && _recentRuns.TryDequeue(out _))
        {
        }
    }

    private void TrackMaxDuration(long observedDurationMilliseconds)
    {
        while (true)
        {
            long currentMax = Volatile.Read(ref _maxDurationMilliseconds);

            if (observedDurationMilliseconds <= currentMax)
            {
                return;
            }

            if (Interlocked.CompareExchange(
                ref _maxDurationMilliseconds,
                observedDurationMilliseconds,
                currentMax) == currentMax)
            {
                return;
            }
        }
    }
}
