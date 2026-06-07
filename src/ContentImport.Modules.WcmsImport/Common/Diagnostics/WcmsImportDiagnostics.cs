using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ContentImport.Modules.WcmsImport.Common.Diagnostics;

public static class WcmsImportDiagnostics
{
    public const string Name = "ContentImport.Modules.WcmsImport";

    public static readonly ActivitySource ActivitySource = new(Name);

    public static readonly Meter Meter = new(Name);

    public static readonly Counter<long> ImportsStarted = Meter.CreateCounter<long>(
        "content_import_imports_started_total",
        description: "Number of content import runs started.");

    public static readonly Counter<long> ItemsImported = Meter.CreateCounter<long>(
        "content_import_items_imported_total",
        description: "Number of content items imported successfully.");

    public static readonly Counter<long> ItemsFailed = Meter.CreateCounter<long>(
        "content_import_items_failed_total",
        description: "Number of content items that failed during import.");

    public static readonly Histogram<double> ImportDurationMilliseconds = Meter.CreateHistogram<double>(
        "content_import_duration_ms",
        unit: "ms",
        description: "Duration of completed content import runs.");

    public static readonly Counter<long> OutboxMessagesStored = Meter.CreateCounter<long>(
        "content_import_outbox_messages_stored_total",
        description: "Number of integration events stored in the outbox.");

    public static readonly Counter<long> OutboxMessagesPublished = Meter.CreateCounter<long>(
        "content_import_outbox_messages_published_total",
        description: "Number of outbox messages published to Kafka.");

    public static readonly Counter<long> OutboxPublishFailures = Meter.CreateCounter<long>(
        "content_import_outbox_publish_failures_total",
        description: "Number of failed outbox publish attempts.");
}
