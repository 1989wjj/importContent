using ContentImport.Modules.WcmsImport.Common.Diagnostics;
using ContentImport.Modules.WcmsImport;
using Microsoft.OpenApi.Models;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

builder.Services.AddWcmsImportModule(builder.Configuration);
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("ContentImport.Api"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource(WcmsImportDiagnostics.Name)
        .AddConsoleExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(WcmsImportDiagnostics.Name)
        .AddConsoleExporter());

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Content Import Demo API",
        Version = "v1",
        Description = "A modular monolith demo that imports WCMS content and publishes a Kafka event when content is available."
    });
});

builder.Services.AddProblemDetails();

WebApplication app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.DocumentTitle = "Content Import Demo API";
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Content Import Demo API v1");
});

app.MapWcmsImportModule();

app.Run();
