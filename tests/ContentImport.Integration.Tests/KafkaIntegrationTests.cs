using System.Text.Json;
using ContentImport.Modules.WcmsImport.Infrastructure.Kafka;
using ContentImport.Modules.WcmsImport.Infrastructure.Outbox;
using ContentImport.ReceiverDashboard.Events;
using ContentImport.ReceiverDashboard.Options;
using ContentImport.ReceiverDashboard.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.Kafka;
using ReceiverContentImportCompletedEvent = ContentImport.ReceiverDashboard.Events.ContentImportCompletedEvent;

namespace ContentImport.Integration.Tests;

[TestFixture]
[Category("Integration")]
public sealed class KafkaIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Test]
    public async Task Receiver_dashboard_consumes_event_published_by_outbox_publisher()
    {
        KafkaContainer? kafka = null;

        try
        {
            kafka = new KafkaBuilder().Build();
            await kafka.StartAsync();
        }
        catch (Exception exception) when (IsDockerUnavailable(exception))
        {
            if (kafka is not null)
            {
                await kafka.DisposeAsync();
            }

            Assert.Ignore($"Docker is not available for Testcontainers Kafka: {exception.GetBaseException().Message}");
            return;
        }

        if (kafka is null)
        {
            Assert.Fail("Kafka container was not created.");
            return;
        }

        try
        {
            string bootstrapServers = kafka.GetBootstrapAddress();
            string topic = $"content.import.completed.{Guid.NewGuid():N}";
            string groupId = $"content-import-integration-{Guid.NewGuid():N}";
            ReceiverContentImportCompletedEvent importCompleted = CreateImportCompletedEvent();
            using var publisher = new KafkaOutboxMessagePublisher(
                Options.Create(new KafkaOptions
                {
                    BootstrapServers = bootstrapServers,
                    ClientId = "content-import-integration-publisher",
                    Topic = topic
                }),
                NullLogger<KafkaOutboxMessagePublisher>.Instance);
            var store = new ImportPerformanceStore(new ReceiverOptions
            {
                BootstrapServers = bootstrapServers,
                ClientId = "content-import-integration-receiver",
                GroupId = groupId,
                Topic = topic,
                ConnectionProbeTimeoutMilliseconds = 5_000,
                RetryDelaySeconds = 1
            });
            var receiver = new KafkaImportEventReceiver(
                Options.Create(new ReceiverOptions
                {
                    BootstrapServers = bootstrapServers,
                    ClientId = "content-import-integration-receiver",
                    GroupId = groupId,
                    Topic = topic,
                    ConnectionProbeTimeoutMilliseconds = 5_000,
                    RetryDelaySeconds = 1
                }),
                store,
                NullLogger<KafkaImportEventReceiver>.Instance);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));

            await receiver.StartAsync(timeout.Token);

            try
            {
                await publisher.PublishAsync(
                    new OutboxMessageEntity
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Topic = topic,
                        Key = importCompleted.ImportRunId.ToString("N"),
                        EventType = nameof(ReceiverContentImportCompletedEvent),
                        PayloadJson = JsonSerializer.Serialize(importCompleted, JsonOptions),
                        HeadersJson = "{\"event-type\":\"ContentImportCompletedEvent\"}",
                        CreatedAtUtc = DateTimeOffset.UtcNow
                    },
                    timeout.Token);

                await WaitUntilAsync(
                    () => store.ReadSnapshot().TotalRuns == 1,
                    timeout.Token);

                ImportPerformanceSnapshot snapshot = store.ReadSnapshot();

                Assert.Multiple(() =>
                {
                    Assert.That(snapshot.TotalRuns, Is.EqualTo(1));
                    Assert.That(snapshot.TotalImportedCount, Is.EqualTo(importCompleted.ImportedCount));
                    Assert.That(snapshot.TotalFailedCount, Is.EqualTo(importCompleted.FailedCount));
                    Assert.That(snapshot.ImportedByContentType["Article"], Is.EqualTo(3));
                });
            }
            finally
            {
                await receiver.StopAsync(CancellationToken.None);
                receiver.Dispose();
            }
        }
        finally
        {
            await kafka.DisposeAsync();
        }
    }

    private static ReceiverContentImportCompletedEvent CreateImportCompletedEvent()
    {
        DateTimeOffset completedAtUtc = DateTimeOffset.UtcNow;

        return new ReceiverContentImportCompletedEvent(
            Guid.NewGuid(),
            "legacy-wcms",
            3,
            1,
            new Dictionary<string, int> { ["Article"] = 3 },
            completedAtUtc.AddSeconds(-10),
            completedAtUtc);
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        while (!condition())
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    private static bool IsDockerUnavailable(Exception exception)
    {
        string message = exception.ToString();

        return message.Contains("Docker", StringComparison.OrdinalIgnoreCase)
            || message.Contains("docker", StringComparison.OrdinalIgnoreCase)
            || message.Contains("named pipe", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Cannot connect", StringComparison.OrdinalIgnoreCase);
    }
}
