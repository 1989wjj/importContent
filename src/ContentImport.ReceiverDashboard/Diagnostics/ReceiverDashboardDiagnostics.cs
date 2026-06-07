using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ContentImport.ReceiverDashboard.Diagnostics;

public static class ReceiverDashboardDiagnostics
{
    public const string Name = "ContentImport.ReceiverDashboard";

    public static readonly ActivitySource ActivitySource = new(Name);

    public static readonly Meter Meter = new(Name);

    public static readonly Counter<long> EventsConsumed = Meter.CreateCounter<long>(
        "content_import_receiver_events_consumed_total",
        description: "Number of content import events accepted by the receiver.");

    public static readonly Counter<long> DuplicateEventsIgnored = Meter.CreateCounter<long>(
        "content_import_receiver_duplicate_events_total",
        description: "Number of duplicate content import events ignored by the receiver inbox.");

    public static readonly Counter<long> ReceiverErrors = Meter.CreateCounter<long>(
        "content_import_receiver_errors_total",
        description: "Number of receiver-side Kafka or payload processing errors.");

    public static readonly Histogram<double> EventProcessingLatencyMilliseconds = Meter.CreateHistogram<double>(
        "content_import_receiver_event_latency_ms",
        unit: "ms",
        description: "Time between event completion and receiver processing.");
}
