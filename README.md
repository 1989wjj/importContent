# Content Import Demo

This is a small .NET 8 modular monolith for importing content from a current WCMS and notifying upstream systems when imported content is available.

It is intentionally compact for an interview task while still showing the requested engineering concepts: modular monolith boundaries, vertical slice architecture, SOLID design, MediatR, FluentValidation, bounded async parallelism, memory-conscious streaming, thread-safe collections, EF Core with SQLite, outbox/inbox reliability, NUnit tests, Testcontainers Kafka integration tests, OpenTelemetry, Swagger, and CI.

## Architecture

```text
ContentImport.Api
  -> ContentImport.Modules.WcmsImport
       -> Features
            -> ImportContent
            -> GetImportedContent
       -> Domain
       -> Infrastructure
            -> SQLite imported-content store
            -> SQLite outbox
            -> Kafka outbox publisher
       -> Common

ContentImport.ReceiverDashboard
  -> Kafka import-completed consumer
  -> SQLite consumed-event inbox/audit
  -> Thread-safe performance aggregation
  -> Light dashboard for real consumed events
```

`ContentImport.Api` is only the host and composition root. It registers the module with `AddWcmsImportModule(...)` and maps the module endpoints with `MapWcmsImportModule()`.

The `ContentImport.Modules.WcmsImport` assembly is the module boundary. It owns its domain model, vertical slices, abstractions, persistence adapter, JSON source adapter, Kafka publisher, validators, and MediatR handlers. This is the modular monolith part: everything deploys as one app, but the code is organized around autonomous modules instead of global technical layers.

`ContentImport.ReceiverDashboard` is a separate project in the same solution that acts as a downstream receiver. It consumes the same Kafka `content.import.completed` event, stores consumed import events in SQLite for inbox/idempotency/audit, keeps operational metrics in thread-safe collections, and exposes a small dashboard for Kafka connection state, throughput, success rate, source-system mix, content-type mix, and recent import runs.

## Vertical Slices

The module has three current slices:

- `Features/ImportContent`: request DTO, MediatR command, validator, handler, import service, summary models, and import event.
- `Features/ImportContentFromFile`: upload command, validator, handler, and streaming file reader path for multipart JSON, CSV, and Excel `.xlsx` imports.
- `Features/GetImportedContent`: MediatR query, handler, and response DTO.

Each slice keeps the code needed for a user/system action close together. The API does not call repositories or services directly; it sends commands/queries through MediatR inside the module.

FluentValidation is registered as a MediatR pipeline behavior, so command validation runs before the handler/use case executes. Invalid import requests return a `400 ValidationProblem` response.

## Event-Driven Part

The import is command-triggered and event-notifying, with a real receiver-side Kafka consumer included:

1. `POST /imports` sends `StartContentImportCommand`, or `POST /imports/files` sends `StartContentImportFromFileCommand`.
2. The import slice streams external WCMS content with `IAsyncEnumerable`.
3. Items are imported with bounded `Parallel.ForEachAsync`.
4. Successfully imported content is saved.
5. `ContentImportCompletedEvent` is written to the SQLite outbox in the same module boundary.
6. The outbox dispatcher publishes pending messages to Kafka on `content.import.completed`.
7. `ContentImport.ReceiverDashboard` consumes that Kafka event, writes it to its SQLite inbox/idempotency table, and updates dashboard metrics.

This is event-notifying rather than fully event-sourced: the import starts from an API command, then downstream systems are notified asynchronously through Kafka. A fuller production version could add an `ImportRequested` consumer if imports themselves should be initiated by events.

## Key Design Choices

- `Parallel.ForEachAsync` uses `MaxDegreeOfParallelism` to avoid unbounded task creation.
- `IAsyncEnumerable<ExternalContentItem>` keeps large WCMS exports streaming instead of materializing everything with `ToList()`.
- `ConcurrentDictionary`, `ConcurrentQueue`, and `Interlocked` protect shared import state across parallel workers.
- `IQueryable` is not exposed outside persistence; the feature slices depend on streaming and repository contracts instead.
- EF Core SQLite is registered behind `IContentRepository` and `IImportedContentReader`, so the import slice remains persistence-ignorant.
- `IDbContextFactory` is used instead of a shared scoped `DbContext` because import writes happen in parallel.
- The SQLite content adapter serializes flexible metadata to JSON and uses a unique source-system/external-id index for upserts.
- The outbox stores integration events before Kafka publish, so temporary Kafka outages do not lose successful imports.
- The receiver dashboard stores consumed event ids in SQLite, giving the downstream side inbox/idempotency protection.
- Kafka publishing is behind `IOutboxMessagePublisher`, so the transport can be replaced or mocked.
- OpenTelemetry traces and metrics are registered in both apps with demo console exporters.
- The module owns its own infrastructure adapters, keeping module coupling explicit.

## Run Locally

Fast path on Windows PowerShell:

```powershell
.\scripts\start-local-stack.ps1
```

This starts Kafka with Docker Compose, waits for `127.0.0.1:9092`, creates the `content.import.completed` topic, starts the API, starts the receiver dashboard, and prints the URLs. Stop everything with:

```powershell
.\scripts\stop-local-stack.ps1
```

Manual path:

Start Kafka:

```powershell
docker compose up -d
```

The local Kafka listener is advertised as `127.0.0.1:9092` to avoid Windows `localhost`/IPv6 connection issues. If Kafka was already running before changing this file, recreate the containers so the advertised listener is refreshed:

```powershell
docker compose down
docker compose up -d --force-recreate
```

Run the API:

```powershell
dotnet run --project src/ContentImport.Api/ContentImport.Api.csproj --urls http://localhost:5000
```

By default the API stores imported content in SQLite:

```text
src/ContentImport.Api/App_Data/content-import-dev.db
```

Open Swagger UI:

```text
http://localhost:5000/swagger
```

Run the receiver dashboard in a second terminal:

```powershell
dotnet run --project src/ContentImport.ReceiverDashboard/ContentImport.ReceiverDashboard.csproj --urls http://localhost:5001
```

By default the receiver stores consumed Kafka events in SQLite:

```text
src/ContentImport.ReceiverDashboard/App_Data/receiver-dashboard-dev.db
```

Open the dashboard:

```text
http://localhost:5001/dashboard
```

The receiver dashboard consumes Kafka when Kafka is running. If Kafka is not available yet, the dashboard stays online and shows a waiting/reconnecting state while the receiver retries in the background. Metrics update only when the API publishes `ContentImportCompletedEvent` messages and the receiver consumes them from Kafka.

Read the dashboard metrics as JSON:

```powershell
curl http://localhost:5001/api/performance
```

Trigger an import:

```powershell
curl -X POST http://localhost:5000/imports `
  -H "Content-Type: application/json" `
  -d "{\"sourceSystem\":\"legacy-wcms\",\"maxDegreeOfParallelism\":4,\"failureReportLimit\":25}"
```

After the import completes, the API publishes `ContentImportCompletedEvent` to Kafka. The receiver dashboard consumes that event and updates `/dashboard` and `/api/performance`.

Trigger an import by uploading a JSON export file:

```powershell
curl -X POST http://localhost:5000/imports/files `
  -F "sourceSystem=legacy-wcms" `
  -F "maxDegreeOfParallelism=4" `
  -F "failureReportLimit=25" `
  -F "file=@src/ContentImport.Api/sample-data/content-items.json;type=application/json"
```

Trigger an import by uploading a CSV export file:

```powershell
curl -X POST http://localhost:5000/imports/files `
  -F "sourceSystem=legacy-wcms-csv" `
  -F "maxDegreeOfParallelism=4" `
  -F "failureReportLimit=25" `
  -F "file=@src/ContentImport.Api/sample-data/content-items.csv;type=text/csv"
```

The uploaded file must be a non-empty `.json`, `.csv`, or `.xlsx` file no larger than 25 MB. JSON files are parsed as an array of `ExternalContentItem` objects. CSV and Excel files are parsed as tabular exports with headers such as `externalId`, `contentType`, `title`, `body`, optional `slug`, optional `sourceUri`, and `metadata.*` columns. Unknown non-empty columns are preserved as metadata. Legacy binary `.xls` is intentionally not supported in this dependency-free demo; a production version could add a dedicated adapter package if required.

Inspect saved demo content:

```powershell
curl http://localhost:5000/content
```

Kafka UI is available at:

```text
http://localhost:8081
```

The topic is:

```text
content.import.completed
```

## Test

```powershell
dotnet test ContentImportDemo.sln
```

The unit test project uses NUnit and Coverlet. Coverage is enforced at a minimum of 90% line coverage for the module business code. Composition and external adapter shims such as endpoint registration and Kafka/file adapters are excluded from the unit-test coverage gate because they are better covered by integration tests.

Latest verified coverage:

```text
ContentImport.Modules.WcmsImport: 94.01% line coverage
Total:                            94.01% line coverage
```

The tests cover:

- bounded parallel import behavior;
- failure isolation and failure sample limits;
- no availability event when no content was saved;
- MediatR command/query handlers;
- FluentValidation rules and validation pipeline behavior;
- uploaded-file import command handling for JSON, CSV, and Excel `.xlsx`;
- EF Core SQLite content upsert/read behavior and database initialization;
- outbox storage, successful dispatch, failed dispatch retry state, and disabled-publishing fallback;
- receiver dashboard aggregation, duplicate event protection, recent-run limits, and concurrent metric updates;
- receiver consumed-event SQLite persistence and startup reload;
- domain invariants;
- module in-memory persistence behavior.

The integration test project includes a Testcontainers Kafka test that publishes through the real outbox publisher and consumes with the real receiver dashboard consumer. It requires Docker and is skipped when Docker is not available.

## Extending the Solution

To import from another WCMS, add another `IExternalContentSource` adapter inside the WCMS import module or create a new module if the source is a separate bounded context.

To move from SQLite to SQL Server, replace the SQLite provider registration with SQL Server and add migrations for the same `WcmsImportDbContext` / receiver inbox model. Keep indexing, transactions, and retry behavior inside the module/inbox adapters.

To publish to another event-driven platform, add a different `IOutboxMessagePublisher` implementation. The import slice still talks to `IContentAvailabilityNotifier`, while the outbox owns the transport detail, so Kafka can be replaced by Service Bus, RabbitMQ, or an HTTP webhook without changing the import use case.
