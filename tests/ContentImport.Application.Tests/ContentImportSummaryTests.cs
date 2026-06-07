using ContentImport.Modules.WcmsImport.Features.ImportContent;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class ContentImportSummaryTests
{
    [Test]
    public void FromSummary_creates_event_payload_for_upstream_notification()
    {
        var importRunId = Guid.NewGuid();
        var startedAtUtc = new DateTimeOffset(2026, 6, 5, 1, 0, 0, TimeSpan.Zero);
        var completedAtUtc = startedAtUtc.AddSeconds(7);
        var summary = new ImportRunSummary(
            importRunId,
            "legacy-wcms",
            2,
            1,
            new Dictionary<string, int> { ["Article"] = 2 },
            [new ImportFailure("external-3", "bad payload")],
            startedAtUtc,
            completedAtUtc);

        ContentImportCompletedEvent notification = ContentImportCompletedEvent.FromSummary(summary);

        Assert.Multiple(() =>
        {
            Assert.That(summary.ImportedAnyContent, Is.True);
            Assert.That(summary.HasFailures, Is.True);
            Assert.That(notification.ImportRunId, Is.EqualTo(importRunId));
            Assert.That(notification.SourceSystem, Is.EqualTo("legacy-wcms"));
            Assert.That(notification.ImportedCount, Is.EqualTo(2));
            Assert.That(notification.FailedCount, Is.EqualTo(1));
            Assert.That(notification.ImportedByContentType["Article"], Is.EqualTo(2));
            Assert.That(notification.StartedAtUtc, Is.EqualTo(startedAtUtc));
            Assert.That(notification.CompletedAtUtc, Is.EqualTo(completedAtUtc));
        });
    }

    [Test]
    public void Empty_summary_reports_no_imported_content_and_no_failures()
    {
        var summary = new ImportRunSummary(
            Guid.NewGuid(),
            "legacy-wcms",
            0,
            0,
            new Dictionary<string, int>(),
            [],
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        Assert.Multiple(() =>
        {
            Assert.That(summary.ImportedAnyContent, Is.False);
            Assert.That(summary.HasFailures, Is.False);
        });
    }
}
