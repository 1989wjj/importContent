using System.Text.Json;
using System.Xml;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Common.Behaviors;
using ContentImport.Modules.WcmsImport.Common.Time;
using ContentImport.Modules.WcmsImport.Features.GetImportedContent;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;
using ContentImport.Modules.WcmsImport.Infrastructure.ContentSources;
using ContentImport.Modules.WcmsImport.Infrastructure.Kafka;
using ContentImport.Modules.WcmsImport.Infrastructure.Outbox;
using ContentImport.Modules.WcmsImport.Infrastructure.Persistence;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContentImport.Modules.WcmsImport;

public static class WcmsImportModule
{
    public static IServiceCollection AddWcmsImportModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddMediatR(options =>
            options.RegisterServicesFromAssembly(typeof(WcmsImportModule).Assembly));
        services.AddValidatorsFromAssembly(typeof(WcmsImportModule).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        services.Configure<KafkaOptions>(configuration.GetSection(KafkaOptions.SectionName));
        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));
        services.Configure<FileContentSourceOptions>(configuration.GetSection(FileContentSourceOptions.SectionName));
        services.Configure<WcmsImportPersistenceOptions>(configuration.GetSection(WcmsImportPersistenceOptions.SectionName));

        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddScoped<IContentImportService, ContentImportService>();
        services.TryAddSingleton<IExternalContentSource, JsonFileContentSource>();
        services.TryAddSingleton<IUploadedContentFileReader, UploadedContentFileReader>();
        WcmsImportPersistenceOptions persistenceOptions = AddContentPersistence(services, configuration);

        if (persistenceOptions.UseSqlite)
        {
            AddReliableEventPublishing(services);
        }
        else
        {
            services.TryAddSingleton<IContentAvailabilityNotifier, DisabledContentAvailabilityNotifier>();
        }

        return services;
    }

    private static WcmsImportPersistenceOptions AddContentPersistence(
        IServiceCollection services,
        IConfiguration configuration)
    {
        WcmsImportPersistenceOptions persistenceOptions =
            configuration.GetSection(WcmsImportPersistenceOptions.SectionName)
                .Get<WcmsImportPersistenceOptions>()
            ?? new WcmsImportPersistenceOptions();

        if (!persistenceOptions.UseSqlite)
        {
            services.TryAddSingleton<InMemoryContentStore>();
            services.TryAddSingleton<IContentRepository>(provider => provider.GetRequiredService<InMemoryContentStore>());
            services.TryAddSingleton<IImportedContentReader>(provider => provider.GetRequiredService<InMemoryContentStore>());

            return persistenceOptions;
        }

        services.AddPooledDbContextFactory<WcmsImportDbContext>(options =>
            options.UseSqlite(persistenceOptions.SqliteConnectionString));
        services.TryAddSingleton<SqliteContentStore>();
        services.TryAddSingleton<IContentRepository>(provider => provider.GetRequiredService<SqliteContentStore>());
        services.TryAddSingleton<IImportedContentReader>(provider => provider.GetRequiredService<SqliteContentStore>());
        services.AddHostedService<WcmsImportDatabaseInitializer>();

        return persistenceOptions;
    }

    private static void AddReliableEventPublishing(IServiceCollection services)
    {
        services.TryAddSingleton<IContentAvailabilityNotifier, OutboxContentAvailabilityNotifier>();
        services.TryAddSingleton<IOutboxMessagePublisher, KafkaOutboxMessagePublisher>();
        services.TryAddSingleton<OutboxMessageDispatcher>();
        services.AddHostedService<OutboxDispatcherHostedService>();
    }

    public static IEndpointRouteBuilder MapWcmsImportModule(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder module = endpoints.MapGroup("/");

        module.MapGet("/health", () => Results.Ok(new HealthResponse("Healthy", DateTimeOffset.UtcNow)))
            .WithName("GetHealth")
            .WithTags("Operations")
            .Produces<HealthResponse>();

        module.MapPost("/imports", StartImportAsync)
            .WithName("StartContentImport")
            .WithTags("Imports")
            .Produces<ImportRunSummary>()
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        module.MapPost("/imports/files", StartFileImportAsync)
            .WithName("StartContentImportFromFile")
            .WithTags("Imports")
            .Accepts<StartContentImportFromFileRequest>("multipart/form-data")
            .Produces<ImportRunSummary>()
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);

        module.MapGet("/content", GetImportedContentAsync)
            .WithName("GetImportedContent")
            .WithTags("Content")
            .Produces<IReadOnlyCollection<ImportedContentItem>>();

        return endpoints;
    }

    private static async Task<IResult> StartImportAsync(
        StartImportRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new StartContentImportCommand(
            request.SourceSystem,
            request.MaxDegreeOfParallelism,
            request.FailureReportLimit);

        try
        {
            ImportRunSummary summary = await sender.Send(command, cancellationToken);

            return Results.Ok(summary);
        }
        catch (ValidationException validationException)
        {
            return Results.ValidationProblem(ToValidationProblem(validationException));
        }
    }

    private static async Task<IResult> StartFileImportAsync(
        HttpRequest httpRequest,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (!httpRequest.HasFormContentType)
        {
            return Results.Problem(
                title: "Unsupported content type",
                detail: "Upload the WCMS export as multipart/form-data with a file field named 'file'.",
                statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        IFormCollection form = await httpRequest.ReadFormAsync(cancellationToken);
        IFormFile? file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        Dictionary<string, string[]> errors = ReadFileImportForm(form, file);

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        await using Stream fileContent = file!.OpenReadStream();

        var command = new StartContentImportFromFileCommand(
            ReadFormString(form, "sourceSystem", ContentImportDefaults.SourceSystem),
            ReadFormInt(form, "maxDegreeOfParallelism", ContentImportDefaults.MaxDegreeOfParallelism),
            ReadFormInt(form, "failureReportLimit", ContentImportDefaults.FailureReportLimit),
            file.FileName,
            file.ContentType,
            file.Length,
            fileContent);

        try
        {
            ImportRunSummary summary = await sender.Send(command, cancellationToken);

            return Results.Ok(summary);
        }
        catch (ValidationException validationException)
        {
            return Results.ValidationProblem(ToValidationProblem(validationException));
        }
        catch (JsonException jsonException)
        {
            return Results.ValidationProblem(ToUploadedFileProblem(jsonException));
        }
        catch (InvalidDataException invalidDataException)
        {
            return Results.ValidationProblem(ToUploadedFileProblem(invalidDataException));
        }
        catch (FormatException formatException)
        {
            return Results.ValidationProblem(ToUploadedFileProblem(formatException));
        }
        catch (XmlException xmlException)
        {
            return Results.ValidationProblem(ToUploadedFileProblem(xmlException));
        }
        catch (NotSupportedException notSupportedException)
        {
            return Results.ValidationProblem(ToUploadedFileProblem(notSupportedException));
        }
    }

    private static async Task<IResult> GetImportedContentAsync(
        ISender sender,
        CancellationToken cancellationToken)
    {
        IReadOnlyCollection<ImportedContentItem> content = await sender.Send(
            new GetImportedContentQuery(),
            cancellationToken);

        return Results.Ok(content);
    }

    private static Dictionary<string, string[]> ReadFileImportForm(
        IFormCollection form,
        IFormFile? file)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        if (file is null)
        {
            errors["file"] =
            [
                $"Upload a WCMS export file using a form field named 'file'. Supported formats: {UploadedContentFileFormats.SupportedFileDescription}."
            ];
        }

        AddOptionalIntError(form, "maxDegreeOfParallelism", errors);
        AddOptionalIntError(form, "failureReportLimit", errors);

        return errors;
    }

    private static void AddOptionalIntError(
        IFormCollection form,
        string key,
        Dictionary<string, string[]> errors)
    {
        string value = form[key].ToString();

        if (!string.IsNullOrWhiteSpace(value) && !int.TryParse(value, out _))
        {
            errors[key] = [$"{key} must be a whole number."];
        }
    }

    private static string ReadFormString(
        IFormCollection form,
        string key,
        string defaultValue)
    {
        string value = form[key].ToString();

        return string.IsNullOrWhiteSpace(value)
            ? defaultValue
            : value;
    }

    private static int ReadFormInt(
        IFormCollection form,
        string key,
        int defaultValue)
    {
        string value = form[key].ToString();

        return string.IsNullOrWhiteSpace(value)
            ? defaultValue
            : int.Parse(value);
    }

    private static Dictionary<string, string[]> ToValidationProblem(ValidationException validationException)
    {
        return validationException.Errors
            .GroupBy(error => error.PropertyName)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.ErrorMessage).ToArray());
    }

    private static Dictionary<string, string[]> ToUploadedFileProblem(Exception exception)
    {
        return new Dictionary<string, string[]>
        {
            ["file"] =
            [
                $"The uploaded file could not be parsed as a WCMS export. {exception.Message}"
            ]
        };
    }

    private sealed record HealthResponse(
        string Status,
        DateTimeOffset TimeUtc);
}
