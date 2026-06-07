using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Infrastructure.Kafka;
using ContentImport.Modules.WcmsImport.Infrastructure.Outbox;
using ContentImport.Modules.WcmsImport.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class OutboxTests
{
    [Test]
    public async Task OutboxContentAvailabilityNotifier_stores_import_event_for_reliable_publishing()
    {
        var fixture = await CreateDatabaseFixtureAsync("outbox-store");
        var notifier = new OutboxContentAvailabilityNotifier(
            fixture.Factory,
            Options.Create(new KafkaOptions
            {
                Enabled = true,
                Topic = "content.import.completed"
            }),
            new FixedClock(),
            NullLogger<OutboxContentAvailabilityNotifier>.Instance);
        ContentImportCompletedEvent notification = CreateNotification();

        await notifier.NotifyContentAvailableAsync(notification, CancellationToken.None);

        await using WcmsImportDbContext dbContext = fixture.Factory.CreateDbContext();
        OutboxMessageEntity message = await dbContext.OutboxMessages.SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(message.Topic, Is.EqualTo("content.import.completed"));
            Assert.That(message.Key, Is.EqualTo(notification.ImportRunId.ToString("N")));
            Assert.That(message.EventType, Is.EqualTo(nameof(ContentImportCompletedEvent)));
            Assert.That(message.PayloadJson, Does.Contain(notification.ImportRunId.ToString()));
            Assert.That(message.HeadersJson, Does.Contain("source-system"));
            Assert.That(message.CreatedAtUtc, Is.EqualTo(FixedClock.FixedUtcNow));
            Assert.That(message.PublishedAtUtc, Is.Null);
        });
    }

    [Test]
    public async Task OutboxContentAvailabilityNotifier_skips_storage_when_kafka_is_disabled()
    {
        var fixture = await CreateDatabaseFixtureAsync("outbox-disabled");
        var notifier = new OutboxContentAvailabilityNotifier(
            fixture.Factory,
            Options.Create(new KafkaOptions { Enabled = false }),
            new FixedClock(),
            NullLogger<OutboxContentAvailabilityNotifier>.Instance);

        await notifier.NotifyContentAvailableAsync(CreateNotification(), CancellationToken.None);

        await using WcmsImportDbContext dbContext = fixture.Factory.CreateDbContext();

        Assert.That(await dbContext.OutboxMessages.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task OutboxMessageDispatcher_publishes_pending_messages_and_marks_them_complete()
    {
        var fixture = await CreateDatabaseFixtureAsync("outbox-dispatch");
        var publisher = new RecordingOutboxPublisher();
        await SeedOutboxMessageAsync(fixture.Factory, "message-2", createdOffsetSeconds: 2);
        await SeedOutboxMessageAsync(fixture.Factory, "message-1", createdOffsetSeconds: 1);
        var dispatcher = new OutboxMessageDispatcher(
            fixture.Factory,
            publisher,
            Options.Create(new OutboxOptions { BatchSize = 10, MaxAttempts = 3 }),
            new FixedClock(),
            NullLogger<OutboxMessageDispatcher>.Instance);

        int publishedCount = await dispatcher.DispatchPendingAsync(CancellationToken.None);

        await using WcmsImportDbContext dbContext = fixture.Factory.CreateDbContext();
        OutboxMessageEntity[] messages = await dbContext.OutboxMessages.ToArrayAsync();

        Assert.Multiple(() =>
        {
            Assert.That(publishedCount, Is.EqualTo(2));
            Assert.That(publisher.PublishedMessageIds, Is.EqualTo(new[] { "message-1", "message-2" }));
            Assert.That(messages, Has.All.Property(nameof(OutboxMessageEntity.AttemptCount)).EqualTo(1));
            Assert.That(messages, Has.All.Property(nameof(OutboxMessageEntity.PublishedAtUtc)).EqualTo(FixedClock.FixedUtcNow));
            Assert.That(messages, Has.All.Property(nameof(OutboxMessageEntity.LastError)).Null);
        });
    }

    [Test]
    public async Task OutboxMessageDispatcher_records_failure_and_leaves_message_pending_for_retry()
    {
        var fixture = await CreateDatabaseFixtureAsync("outbox-failure");
        await SeedOutboxMessageAsync(fixture.Factory, "message-1", createdOffsetSeconds: 1);
        var dispatcher = new OutboxMessageDispatcher(
            fixture.Factory,
            new ThrowingOutboxPublisher(),
            Options.Create(new OutboxOptions { BatchSize = 10, MaxAttempts = 3 }),
            new FixedClock(),
            NullLogger<OutboxMessageDispatcher>.Instance);

        int publishedCount = await dispatcher.DispatchPendingAsync(CancellationToken.None);

        await using WcmsImportDbContext dbContext = fixture.Factory.CreateDbContext();
        OutboxMessageEntity message = await dbContext.OutboxMessages.SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(publishedCount, Is.EqualTo(0));
            Assert.That(message.AttemptCount, Is.EqualTo(1));
            Assert.That(message.LastAttemptAtUtc, Is.EqualTo(FixedClock.FixedUtcNow));
            Assert.That(message.PublishedAtUtc, Is.Null);
            Assert.That(message.LastError, Does.Contain("Kafka unavailable"));
        });
    }

    [Test]
    public async Task DisabledContentAvailabilityNotifier_completes_without_publishing()
    {
        var notifier = new DisabledContentAvailabilityNotifier(
            NullLogger<DisabledContentAvailabilityNotifier>.Instance);

        await notifier.NotifyContentAvailableAsync(CreateNotification(), CancellationToken.None);

        Assert.Pass();
    }

    private static async Task<DatabaseFixture> CreateDatabaseFixtureAsync(string prefix)
    {
        string directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, "sqlite-tests");
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, $"{prefix}-{Guid.NewGuid():N}.db");
        string connectionString = $"Data Source={databasePath};Cache=Shared;Default Timeout=30";
        DbContextOptions<WcmsImportDbContext> options = new DbContextOptionsBuilder<WcmsImportDbContext>()
            .UseSqlite(connectionString)
            .Options;
        var factory = new StaticDbContextFactory<WcmsImportDbContext>(
            options,
            dbOptions => new WcmsImportDbContext(dbOptions));

        await using WcmsImportDbContext dbContext = factory.CreateDbContext();
        await dbContext.Database.EnsureCreatedAsync();

        return new DatabaseFixture(factory);
    }

    private static async Task SeedOutboxMessageAsync(
        StaticDbContextFactory<WcmsImportDbContext> factory,
        string id,
        int createdOffsetSeconds)
    {
        await using WcmsImportDbContext dbContext = factory.CreateDbContext();
        dbContext.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = id,
            Topic = "content.import.completed",
            Key = id,
            EventType = nameof(ContentImportCompletedEvent),
            PayloadJson = "{}",
            HeadersJson = "{}",
            CreatedAtUtc = FixedClock.FixedUtcNow.AddSeconds(createdOffsetSeconds)
        });
        await dbContext.SaveChangesAsync();
    }

    private static ContentImportCompletedEvent CreateNotification()
    {
        return new ContentImportCompletedEvent(
            Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
            "legacy-wcms",
            3,
            1,
            new Dictionary<string, int> { ["Article"] = 3 },
            FixedClock.FixedUtcNow.AddSeconds(-30),
            FixedClock.FixedUtcNow);
    }

    private sealed record DatabaseFixture(StaticDbContextFactory<WcmsImportDbContext> Factory);

    private sealed class FixedClock : IClock
    {
        public static readonly DateTimeOffset FixedUtcNow = new(2026, 6, 5, 10, 0, 0, TimeSpan.Zero);

        public DateTimeOffset UtcNow => FixedUtcNow;
    }

    private sealed class RecordingOutboxPublisher : IOutboxMessagePublisher
    {
        private readonly List<string> _publishedMessageIds = [];

        public IReadOnlyList<string> PublishedMessageIds => _publishedMessageIds;

        public Task PublishAsync(OutboxMessageEntity message, CancellationToken cancellationToken)
        {
            _publishedMessageIds.Add(message.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingOutboxPublisher : IOutboxMessagePublisher
    {
        public Task PublishAsync(OutboxMessageEntity message, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Kafka unavailable during test.");
        }
    }
}
