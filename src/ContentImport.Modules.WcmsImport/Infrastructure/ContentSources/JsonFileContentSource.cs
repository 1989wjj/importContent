using System.Runtime.CompilerServices;
using System.Text.Json;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Infrastructure.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Infrastructure.ContentSources;

public sealed class JsonFileContentSource : IExternalContentSource
{
    private readonly ILogger<JsonFileContentSource> _logger;
    private readonly FileContentSourceOptions _options;

    public JsonFileContentSource(
        IOptions<FileContentSourceOptions> options,
        ILogger<JsonFileContentSource> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
        ContentImportRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string filePath = ResolveFilePath(_options.FilePath);

        _logger.LogInformation(
            "Streaming source content for {SourceSystem} from {FilePath}.",
            request.SourceSystem,
            filePath);

        await using FileStream stream = File.OpenRead(filePath);

        IAsyncEnumerable<ExternalContentItem?> items = JsonSerializer.DeserializeAsyncEnumerable<ExternalContentItem>(
            stream,
            JsonDefaults.Options,
            cancellationToken);

        await foreach (ExternalContentItem? item in items.WithCancellation(cancellationToken))
        {
            if (item is null)
            {
                continue;
            }

            if (_options.ArtificialDelayMilliseconds > 0)
            {
                await Task.Delay(_options.ArtificialDelayMilliseconds, cancellationToken);
            }

            yield return item;
        }
    }

    private static string ResolveFilePath(string configuredPath)
    {
        return Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(AppContext.BaseDirectory, configuredPath);
    }
}
