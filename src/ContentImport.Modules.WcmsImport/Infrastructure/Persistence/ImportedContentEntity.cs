namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

public sealed class ImportedContentEntity
{
    public string Id { get; set; } = string.Empty;

    public string SourceSystem { get; set; } = string.Empty;

    public string ExternalId { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? Slug { get; set; }

    public string? SourceUri { get; set; }

    public string MetadataJson { get; set; } = "{}";

    public DateTimeOffset ImportedAtUtc { get; set; }
}
