using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Domain;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class ContentImportServiceTests
{
    [Test]
    public async Task ImportAsync_imports_items_with_bounded_parallelism_and_publishes_availability_event()
    {
        var source = new StubContentSource(CreateItems(12));
        var repository = new RecordingRepository(TimeSpan.FromMilliseconds(20));
        var notifier = new RecordingNotifier();
        var service = CreateService(source, repository, notifier);

        ImportRunSummary summary = await service.ImportAsync(
            new ContentImportRequest("legacy-wcms", maxDegreeOfParallelism: 4));

        Assert.Multiple(() =>
        {
            Assert.That(summary.ImportedCount, Is.EqualTo(12));
            Assert.That(summary.FailedCount, Is.EqualTo(0));
            Assert.That(repository.SavedItems, Has.Count.EqualTo(12));
            Assert.That(repository.MaxObservedConcurrency, Is.GreaterThan(1).And.LessThanOrEqualTo(4));
        });

        ContentImportCompletedEvent notification = notifier.Notifications.Single();

        Assert.Multiple(() =>
        {
            Assert.That(notification.ImportRunId, Is.EqualTo(summary.ImportRunId));
            Assert.That(notification.ImportedCount, Is.EqualTo(summary.ImportedCount));
            Assert.That(notification.ImportedByContentType, Is.EqualTo(summary.ImportedByContentType));
        });
    }

    [Test]
    public async Task ImportAsync_can_import_uploaded_content_without_using_configured_source()
    {
        var source = new ThrowingContentSource();
        var repository = new RecordingRepository(TimeSpan.Zero);
        var notifier = new RecordingNotifier();
        var service = CreateService(source, repository, notifier);

        ImportRunSummary summary = await service.ImportAsync(
            new ContentImportRequest("uploaded-wcms", maxDegreeOfParallelism: 2),
            ReadUploadedItemsAsync(CreateItems(3)),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(summary.SourceSystem, Is.EqualTo("uploaded-wcms"));
            Assert.That(summary.ImportedCount, Is.EqualTo(3));
            Assert.That(repository.SavedItems, Has.Count.EqualTo(3));
            Assert.That(notifier.Notifications, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task ImportAsync_records_item_failure_and_continues_with_remaining_content()
    {
        var source = new StubContentSource(CreateItems(3));
        var repository = new RecordingRepository(
            TimeSpan.Zero,
            externalIdsToFail: ["external-2"]);
        var notifier = new RecordingNotifier();
        var service = CreateService(source, repository, notifier);

        ImportRunSummary summary = await service.ImportAsync(
            new ContentImportRequest("legacy-wcms", maxDegreeOfParallelism: 2));

        Assert.Multiple(() =>
        {
            Assert.That(summary.ImportedCount, Is.EqualTo(2));
            Assert.That(summary.FailedCount, Is.EqualTo(1));
            Assert.That(summary.SampleFailures.Single().ExternalId, Is.EqualTo("external-2"));
        });

        ContentImportCompletedEvent notification = notifier.Notifications.Single();

        Assert.Multiple(() =>
        {
            Assert.That(notification.ImportedCount, Is.EqualTo(2));
            Assert.That(notification.FailedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ImportAsync_limits_sample_failures_to_requested_report_limit()
    {
        var items = CreateItems(5);
        var source = new StubContentSource(items);
        var repository = new RecordingRepository(
            TimeSpan.Zero,
            externalIdsToFail: items.Select(item => item.ExternalId).ToArray());
        var notifier = new RecordingNotifier();
        var service = CreateService(source, repository, notifier);

        ImportRunSummary summary = await service.ImportAsync(
            new ContentImportRequest("legacy-wcms", failureReportLimit: 2));

        Assert.Multiple(() =>
        {
            Assert.That(summary.ImportedCount, Is.EqualTo(0));
            Assert.That(summary.FailedCount, Is.EqualTo(5));
            Assert.That(summary.SampleFailures, Has.Count.EqualTo(2));
            Assert.That(notifier.Notifications, Is.Empty);
        });
    }

    [Test]
    public async Task ImportAsync_does_not_publish_availability_event_when_nothing_was_saved()
    {
        var items = CreateItems(2);
        var source = new StubContentSource(items);
        var repository = new RecordingRepository(
            TimeSpan.Zero,
            externalIdsToFail: items.Select(item => item.ExternalId).ToArray());
        var notifier = new RecordingNotifier();
        var service = CreateService(source, repository, notifier);

        ImportRunSummary summary = await service.ImportAsync(
            new ContentImportRequest("legacy-wcms"));

        Assert.Multiple(() =>
        {
            Assert.That(summary.ImportedCount, Is.EqualTo(0));
            Assert.That(summary.FailedCount, Is.EqualTo(2));
            Assert.That(repository.SavedItems, Is.Empty);
            Assert.That(notifier.Notifications, Is.Empty);
        });
    }

    [Test]
    public void ImportAsync_honors_cancellation_from_source()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        var service = CreateService(
            new StubContentSource(CreateItems(1)),
            new RecordingRepository(TimeSpan.Zero),
            new RecordingNotifier());

        Assert.That(
            async () => await service.ImportAsync(new ContentImportRequest("legacy-wcms"), cancellationTokenSource.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private static ContentImportService CreateService(
        IExternalContentSource source,
        IContentRepository repository,
        IContentAvailabilityNotifier notifier)
    {
        return new ContentImportService(
            source,
            repository,
            notifier,
            new FixedClock(),
            NullLogger<ContentImportService>.Instance);
    }

    private static IReadOnlyList<ExternalContentItem> CreateItems(int count)
    {
        return Enumerable.Range(1, count)
            .Select(index => new ExternalContentItem
            {
                ExternalId = $"external-{index}",
                ContentType = index % 2 == 0 ? "Article" : "LandingPage",
                Title = $"Imported content {index}",
                Body = $"Body for imported content {index}.",
                Slug = $"imported-content-{index}",
                SourceUri = new Uri($"https://legacy.example.test/content/{index}"),
                Metadata = new Dictionary<string, string>
                {
                    ["source-index"] = index.ToString()
                }
            })
            .ToArray();
    }

    private sealed class StubContentSource : IExternalContentSource
    {
        private readonly IReadOnlyList<ExternalContentItem> _items;

        public StubContentSource(IReadOnlyList<ExternalContentItem> items)
        {
            _items = items;
        }

        public async IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
            ContentImportRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (ExternalContentItem item in _items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return item;
            }
        }
    }

    private sealed class ThrowingContentSource : IExternalContentSource
    {
        public IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
            ContentImportRequest request,
            CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The configured source should not be used for uploaded-file imports.");
        }
    }

    private static async IAsyncEnumerable<ExternalContentItem> ReadUploadedItemsAsync(
        IReadOnlyList<ExternalContentItem> items,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (ExternalContentItem item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return item;
        }
    }

    private sealed class RecordingRepository : IContentRepository
    {
        private readonly TimeSpan _delay;
        private readonly HashSet<string> _externalIdsToFail;
        private readonly ConcurrentBag<ContentItem> _savedItems = new();
        private int _currentConcurrency;
        private int _maxObservedConcurrency;

        public RecordingRepository(
            TimeSpan delay,
            IReadOnlyCollection<string>? externalIdsToFail = null)
        {
            _delay = delay;
            _externalIdsToFail = externalIdsToFail?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        }

        public IReadOnlyCollection<ContentItem> SavedItems => _savedItems.ToArray();

        public int MaxObservedConcurrency => Volatile.Read(ref _maxObservedConcurrency);

        public async Task UpsertAsync(ContentItem contentItem, CancellationToken cancellationToken)
        {
            if (_externalIdsToFail.Contains(contentItem.ExternalId))
            {
                throw new InvalidOperationException($"Simulated repository failure for {contentItem.ExternalId}.");
            }

            int current = Interlocked.Increment(ref _currentConcurrency);
            TrackMaxConcurrency(current);

            try
            {
                if (_delay > TimeSpan.Zero)
                {
                    await Task.Delay(_delay, cancellationToken);
                }

                _savedItems.Add(contentItem);
            }
            finally
            {
                Interlocked.Decrement(ref _currentConcurrency);
            }
        }

        private void TrackMaxConcurrency(int observedConcurrency)
        {
            while (true)
            {
                int currentMax = Volatile.Read(ref _maxObservedConcurrency);

                if (observedConcurrency <= currentMax)
                {
                    return;
                }

                if (Interlocked.CompareExchange(
                    ref _maxObservedConcurrency,
                    observedConcurrency,
                    currentMax) == currentMax)
                {
                    return;
                }
            }
        }
    }

    private sealed class RecordingNotifier : IContentAvailabilityNotifier
    {
        private readonly ConcurrentBag<ContentImportCompletedEvent> _notifications = new();

        public IReadOnlyCollection<ContentImportCompletedEvent> Notifications => _notifications.ToArray();

        public Task NotifyContentAvailableAsync(
            ContentImportCompletedEvent notification,
            CancellationToken cancellationToken)
        {
            _notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 6, 5, 0, 0, 0, TimeSpan.Zero);
    }
}
