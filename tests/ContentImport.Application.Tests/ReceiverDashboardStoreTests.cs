using ContentImport.ReceiverDashboard.Events;
using ContentImport.ReceiverDashboard.Options;
using ContentImport.ReceiverDashboard.Persistence;
using ContentImport.ReceiverDashboard.Services;
using Microsoft.EntityFrameworkCore;
using ReceiverEvent = ContentImport.ReceiverDashboard.Events.ContentImportCompletedEvent;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class ReceiverDashboardStoreTests
{
    [Test]
    public void TryRecord_updates_performance_snapshot()
    {
        var store = new ImportPerformanceStore();
        DateTimeOffset startedAtUtc = new(2026, 6, 5, 8, 0, 0, TimeSpan.Zero);
        DateTimeOffset completedAtUtc = startedAtUtc.AddSeconds(2);
        DateTimeOffset receivedAtUtc = completedAtUtc.AddMilliseconds(150);

        bool accepted = store.TryRecord(
            CreateEvent(
                Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                "legacy-wcms",
                importedCount: 10,
                failedCount: 2,
                startedAtUtc,
                completedAtUtc,
                new Dictionary<string, int>
                {
                    ["Article"] = 7,
                    ["LandingPage"] = 3
                }),
            receivedAtUtc,
            out var observation);

        var snapshot = store.ReadSnapshot();

        Assert.Multiple(() =>
        {
            Assert.That(accepted, Is.True);
            Assert.That(observation.ThroughputPerSecond, Is.EqualTo(5));
            Assert.That(snapshot.LastUpdatedUtc, Is.EqualTo(receivedAtUtc));
            Assert.That(snapshot.TotalRuns, Is.EqualTo(1));
            Assert.That(snapshot.TotalImportedCount, Is.EqualTo(10));
            Assert.That(snapshot.TotalFailedCount, Is.EqualTo(2));
            Assert.That(snapshot.SuccessRatePercent, Is.EqualTo(83.33));
            Assert.That(snapshot.AverageImportedPerRun, Is.EqualTo(10));
            Assert.That(snapshot.AverageDurationMilliseconds, Is.EqualTo(2_000));
            Assert.That(snapshot.AverageThroughputPerSecond, Is.EqualTo(5));
            Assert.That(snapshot.MaxDurationMilliseconds, Is.EqualTo(2_000));
            Assert.That(snapshot.ImportedBySourceSystem["legacy-wcms"], Is.EqualTo(10));
            Assert.That(snapshot.ImportedByContentType["Article"], Is.EqualTo(7));
            Assert.That(snapshot.ImportedByContentType["LandingPage"], Is.EqualTo(3));
            Assert.That(snapshot.RecentRuns.Single().ImportRunId, Is.EqualTo(observation.ImportRunId));
        });
    }

    [Test]
    public void TryRecord_ignores_duplicate_import_runs()
    {
        var store = new ImportPerformanceStore();
        Guid importRunId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        ReceiverEvent notification = CreateEvent(importRunId, importedCount: 4);

        bool firstAccepted = store.TryRecord(notification, DateTimeOffset.UtcNow, out var firstObservation);
        bool secondAccepted = store.TryRecord(notification, DateTimeOffset.UtcNow.AddSeconds(1), out var secondObservation);

        var snapshot = store.ReadSnapshot();

        Assert.Multiple(() =>
        {
            Assert.That(firstAccepted, Is.True);
            Assert.That(secondAccepted, Is.False);
            Assert.That(secondObservation, Is.EqualTo(firstObservation));
            Assert.That(snapshot.TotalRuns, Is.EqualTo(1));
            Assert.That(snapshot.TotalImportedCount, Is.EqualTo(4));
            Assert.That(snapshot.RecentRuns, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ReadSnapshot_limits_recent_runs_to_configured_window()
    {
        var store = new ImportPerformanceStore(recentRunLimit: 2);
        DateTimeOffset receivedAtUtc = new(2026, 6, 5, 9, 0, 0, TimeSpan.Zero);
        Guid firstRunId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        Guid secondRunId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        Guid thirdRunId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

        store.TryRecord(CreateEvent(firstRunId, importedCount: 1), receivedAtUtc, out _);
        store.TryRecord(CreateEvent(secondRunId, importedCount: 2), receivedAtUtc.AddSeconds(1), out _);
        store.TryRecord(CreateEvent(thirdRunId, importedCount: 3), receivedAtUtc.AddSeconds(2), out _);

        var recentRuns = store.ReadSnapshot().RecentRuns.ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(recentRuns, Has.Length.EqualTo(2));
            Assert.That(recentRuns[0].ImportRunId, Is.EqualTo(thirdRunId));
            Assert.That(recentRuns[1].ImportRunId, Is.EqualTo(secondRunId));
        });
    }

    [Test]
    public async Task TryRecord_accepts_concurrent_receiver_updates()
    {
        var store = new ImportPerformanceStore(recentRunLimit: 50);
        DateTimeOffset receivedAtUtc = new(2026, 6, 5, 10, 0, 0, TimeSpan.Zero);
        var notifications = Enumerable
            .Range(0, 50)
            .Select(index => CreateEvent(Guid.NewGuid(), $"legacy-wcms-{index % 3}", importedCount: 2))
            .ToArray();

        await Task.WhenAll(notifications.Select((notification, index) => Task.Run(() =>
            store.TryRecord(notification, receivedAtUtc.AddMilliseconds(index), out _))));

        var snapshot = store.ReadSnapshot();

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.TotalRuns, Is.EqualTo(50));
            Assert.That(snapshot.TotalImportedCount, Is.EqualTo(100));
            Assert.That(snapshot.RecentRuns, Has.Count.EqualTo(50));
            Assert.That(snapshot.ImportedBySourceSystem.Values.Sum(), Is.EqualTo(100));
        });
    }

    [Test]
    public void ReadSnapshot_includes_real_kafka_receiver_status()
    {
        var store = new ImportPerformanceStore(new ReceiverOptions
        {
            BootstrapServers = "broker:9092",
            Topic = "content.import.completed",
            GroupId = "dashboard-tests",
            RecentRunLimit = 10
        });
        DateTimeOffset updatedAtUtc = new(2026, 6, 6, 8, 30, 0, TimeSpan.Zero);

        store.ReportReceiverStatus(
            ReceiverConnectionStatus.Connected,
            "Subscribed to topic.",
            updatedAtUtc);

        var snapshot = store.ReadSnapshot();

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.TotalRuns, Is.EqualTo(0));
            Assert.That(snapshot.ReceiverStatus.Status, Is.EqualTo(ReceiverConnectionStatus.Connected));
            Assert.That(snapshot.ReceiverStatus.BootstrapServers, Is.EqualTo("broker:9092"));
            Assert.That(snapshot.ReceiverStatus.Topic, Is.EqualTo("content.import.completed"));
            Assert.That(snapshot.ReceiverStatus.GroupId, Is.EqualTo("dashboard-tests"));
            Assert.That(snapshot.ReceiverStatus.UpdatedAtUtc, Is.EqualTo(updatedAtUtc));
            Assert.That(snapshot.ReceiverStatus.Detail, Is.EqualTo("Subscribed to topic."));
        });
    }

    [Test]
    public async Task TryRecord_persists_consumed_kafka_event_and_reloads_it_on_startup()
    {
        string connectionString = CreateSqliteConnectionString("receiver-dashboard");
        DbContextOptions<ReceiverDashboardDbContext> dbOptions =
            new DbContextOptionsBuilder<ReceiverDashboardDbContext>()
                .UseSqlite(connectionString)
                .Options;
        var factory = new StaticDbContextFactory<ReceiverDashboardDbContext>(
            dbOptions,
            options => new ReceiverDashboardDbContext(options));

        await using (ReceiverDashboardDbContext setupContext = factory.CreateDbContext())
        {
            await setupContext.Database.EnsureCreatedAsync();
        }

        var receiverOptions = new ReceiverOptions
        {
            BootstrapServers = "broker:9092",
            Topic = "content.import.completed",
            GroupId = "dashboard-tests",
            RecentRunLimit = 10,
            SqliteConnectionString = connectionString
        };
        var firstStore = new ImportPerformanceStore(receiverOptions, factory);
        ReceiverEvent notification = CreateEvent(
            Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"),
            importedCount: 6);

        bool accepted = firstStore.TryRecord(notification, DateTimeOffset.UtcNow, out _);
        var reloadedStore = new ImportPerformanceStore(receiverOptions, factory);
        int loadedCount = await reloadedStore.LoadPersistedRunsAsync(CancellationToken.None);
        bool duplicateAccepted = reloadedStore.TryRecord(notification, DateTimeOffset.UtcNow.AddSeconds(1), out _);
        var snapshot = reloadedStore.ReadSnapshot();

        Assert.Multiple(() =>
        {
            Assert.That(accepted, Is.True);
            Assert.That(loadedCount, Is.EqualTo(1));
            Assert.That(duplicateAccepted, Is.False);
            Assert.That(snapshot.TotalRuns, Is.EqualTo(1));
            Assert.That(snapshot.TotalImportedCount, Is.EqualTo(6));
        });
    }

    private static ReceiverEvent CreateEvent(
        Guid? importRunId = null,
        string sourceSystem = "legacy-wcms",
        int importedCount = 1,
        int failedCount = 0,
        DateTimeOffset? startedAtUtc = null,
        DateTimeOffset? completedAtUtc = null,
        IReadOnlyDictionary<string, int>? importedByContentType = null)
    {
        DateTimeOffset started = startedAtUtc ?? new DateTimeOffset(2026, 6, 5, 7, 0, 0, TimeSpan.Zero);
        DateTimeOffset completed = completedAtUtc ?? started.AddSeconds(1);

        return new ReceiverEvent(
            importRunId ?? Guid.NewGuid(),
            sourceSystem,
            importedCount,
            failedCount,
            importedByContentType ?? new Dictionary<string, int> { ["Article"] = importedCount },
            started,
            completed);
    }

    private static string CreateSqliteConnectionString(string prefix)
    {
        string directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, "sqlite-tests");
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, $"{prefix}-{Guid.NewGuid():N}.db");

        return $"Data Source={databasePath};Cache=Shared;Default Timeout=30";
    }
}
