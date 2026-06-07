namespace ContentImport.Modules.WcmsImport.Infrastructure.ContentSources;

public sealed class FileContentSourceOptions
{
    public const string SectionName = "FileContentSource";

    public string FilePath { get; init; } = "sample-data/content-items.json";

    public int ArtificialDelayMilliseconds { get; init; }
}
