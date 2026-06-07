namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record ExternalContentItem
{
    public required string ExternalId { get; init; }

    public required string ContentType { get; init; }

    public required string Title { get; init; }

    public required string Body { get; init; }

    public string? Slug { get; init; }

    public Uri? SourceUri { get; init; }

    public Dictionary<string, string> Metadata { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
