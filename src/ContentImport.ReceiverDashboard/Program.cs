using ContentImport.ReceiverDashboard.Dashboard;
using ContentImport.ReceiverDashboard.Diagnostics;
using ContentImport.ReceiverDashboard.Options;
using ContentImport.ReceiverDashboard.Persistence;
using ContentImport.ReceiverDashboard.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("ContentImport.ReceiverDashboard"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource(ReceiverDashboardDiagnostics.Name)
        .AddConsoleExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(ReceiverDashboardDiagnostics.Name)
        .AddConsoleExporter());

builder.Services.Configure<ReceiverOptions>(
    builder.Configuration.GetSection(ReceiverOptions.SectionName));
ReceiverOptions receiverOptions = builder.Configuration
    .GetSection(ReceiverOptions.SectionName)
    .Get<ReceiverOptions>()
    ?? new ReceiverOptions();
builder.Services.AddPooledDbContextFactory<ReceiverDashboardDbContext>(options =>
    options.UseSqlite(receiverOptions.SqliteConnectionString));
builder.Services.AddSingleton(provider =>
    new ImportPerformanceStore(
        provider.GetRequiredService<IOptions<ReceiverOptions>>(),
        provider.GetRequiredService<IDbContextFactory<ReceiverDashboardDbContext>>()));
builder.Services.AddHostedService<ReceiverDashboardDatabaseInitializer>();
builder.Services.AddHostedService<KafkaImportEventReceiver>();
builder.Services.AddProblemDetails();

WebApplication app = builder.Build();

app.MapGet("/", () => Results.Redirect("/dashboard"));

app.MapGet("/dashboard", () => Results.Content(DashboardPage.Html, "text/html"))
    .WithName("GetDashboard");

app.MapGet("/health", (ImportPerformanceStore store) => Results.Ok(new
{
    status = "Healthy",
    timeUtc = DateTimeOffset.UtcNow,
    receiver = store.ReadReceiverStatus()
}))
    .WithName("GetReceiverHealth");

app.MapGet("/api/performance", (ImportPerformanceStore store) => Results.Ok(store.ReadSnapshot()))
    .WithName("GetImportPerformance");

app.Run();
