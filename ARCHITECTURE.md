# Architecture

This solution is a .NET 8 modular monolith using Vertical Slice Architecture for the WCMS import capability, plus a separate receiver dashboard project that behaves like a downstream system.

## Module Boundaries

```mermaid
flowchart LR
    API["ContentImport.Api\nHost, Swagger, OpenTelemetry"]
    Module["WcmsImport Module\nVertical slices, domain, ports"]
    Receiver["Receiver Dashboard\nKafka consumer, inbox, dashboard"]
    Kafka["Kafka\ncontent.import.completed"]
    ApiDb[("SQLite\nImportedContent + OutboxMessages")]
    ReceiverDb[("SQLite\nReceivedImportEvents inbox")]

    API --> Module
    Module --> ApiDb
    Module --> Kafka
    Kafka --> Receiver
    Receiver --> ReceiverDb
```

`ContentImport.Api` is the composition root. `ContentImport.Modules.WcmsImport` owns import use cases, domain rules, persistence, validation, MediatR handlers, and Kafka publishing. `ContentImport.ReceiverDashboard` is intentionally separate to show a real downstream consumer.

## Import And Outbox Flow

```mermaid
sequenceDiagram
    participant Client
    participant API as API endpoint
    participant Handler as MediatR handler
    participant Import as Import service
    participant DB as SQLite
    participant Outbox as Outbox dispatcher
    participant Kafka

    Client->>API: POST /imports or /imports/files
    API->>Handler: Send command
    Handler->>Import: ImportAsync
    Import->>Import: Stream with IAsyncEnumerable
    Import->>Import: Parallel.ForEachAsync bounded workers
    Import->>DB: Upsert imported content
    Import->>DB: Insert OutboxMessages row
    Outbox->>DB: Poll unpublished messages
    Outbox->>Kafka: Publish ContentImportCompletedEvent
    Outbox->>DB: Mark PublishedAtUtc
```

The outbox prevents a successful import from being lost if Kafka is temporarily unavailable. The import commits the integration event as data first; a background dispatcher retries publishing until it succeeds or reaches the configured attempt limit.

## Receiver Inbox Flow

```mermaid
sequenceDiagram
    participant Kafka
    participant Receiver as Receiver dashboard consumer
    participant Inbox as SQLite inbox
    participant Metrics as Thread-safe metrics store
    participant UI as Dashboard/API

    Kafka->>Receiver: ContentImportCompletedEvent
    Receiver->>Inbox: Insert ReceivedImportEvents by ImportRunId
    alt first time seen
        Receiver->>Metrics: Apply observation
        Receiver->>Kafka: Commit offset
    else duplicate
        Receiver->>Metrics: Count duplicate
        Receiver->>Kafka: Commit offset
    end
    UI->>Metrics: Read performance snapshot
```

The receiver uses `ReceivedImportEvents.ImportRunId` as an idempotency key. A duplicate Kafka delivery becomes a harmless no-op instead of double-counting dashboard totals.

## Reliability And Observability

- Reliable publishing: `OutboxMessages` stores topic, key, headers, payload, attempts, last error, and publish timestamp.
- Idempotent receiving: `ReceivedImportEvents` stores the consumed event id, payload, processed time, and aggregate fields used by the dashboard.
- Async throughput: imports stream content with `IAsyncEnumerable` and process items through bounded `Parallel.ForEachAsync`.
- Memory discipline: large exports are not materialized by the import service; shared counters use `ConcurrentDictionary`, `ConcurrentQueue`, and `Interlocked`.
- Observability: OpenTelemetry traces and metrics are registered in both apps, with console exporters for the demo and named meters/activity sources for replacement with OTLP.
- Integration proof: `ContentImport.Integration.Tests` uses Testcontainers Kafka to publish through the outbox publisher and consume with the real receiver.

## Trade-Offs

- SQLite keeps the demo self-contained. For production, SQL Server or PostgreSQL plus EF migrations would be a better fit for concurrent operators and operational tooling.
- `EnsureCreated` is simple for assessment setup. Production should use migrations, schema versioning, and deployment checks.
- The outbox dispatcher is process-local. A production multi-instance deployment would need row claiming or leasing so only one instance publishes a message at a time.
- Console OpenTelemetry exporters are visible during local runs. Production should send traces and metrics to an OTLP collector such as Aspire Dashboard, Jaeger, Grafana, or Application Insights.
- Testcontainers gives a real Kafka test, but it requires Docker. The test skips when Docker is unavailable so regular unit tests remain runnable on lightweight machines.
