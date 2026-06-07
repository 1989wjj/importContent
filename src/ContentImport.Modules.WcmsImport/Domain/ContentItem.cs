namespace ContentImport.Modules.WcmsImport.Domain;

public sealed class ContentItem
{
    private readonly IReadOnlyDictionary<string, string> _metadata;

    private ContentItem(
        ContentId id,
        string sourceSystem,
        string externalId,
        string contentType,
        string title,
        string body,
        string? slug,
        Uri? sourceUri,
        IReadOnlyDictionary<string, string> metadata,
        DateTimeOffset importedAtUtc)
    {
        Id = id;
        SourceSystem = sourceSystem;
        ExternalId = externalId;
        ContentType = contentType;
        Title = title;
        Body = body;
        Slug = slug;
        SourceUri = sourceUri;
        _metadata = metadata;
        ImportedAtUtc = importedAtUtc;
    }

    public ContentId Id { get; }

    public string SourceSystem { get; }

    public string ExternalId { get; }

    public string ContentType { get; }

    public string Title { get; }

    public string Body { get; }

    public string? Slug { get; }

    public Uri? SourceUri { get; }

    public IReadOnlyDictionary<string, string> Metadata => _metadata;

    public DateTimeOffset ImportedAtUtc { get; }

    public static ContentItem ImportedFrom(
        string sourceSystem,
        string externalId,
        string contentType,
        string title,
        string body,
        string? slug,
        Uri? sourceUri,
        IReadOnlyDictionary<string, string>? metadata,
        DateTimeOffset importedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("Content type is required.", nameof(contentType));
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Title is required.", nameof(title));
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new ArgumentException("Body is required.", nameof(body));
        }

        return new ContentItem(
            ContentId.FromExternalReference(sourceSystem, externalId),
            sourceSystem.Trim(),
            externalId.Trim(),
            contentType.Trim(),
            title.Trim(),
            body,
            string.IsNullOrWhiteSpace(slug) ? null : slug.Trim(),
            sourceUri,
            CopyMetadata(metadata),
            importedAtUtc);
    }

    private static IReadOnlyDictionary<string, string> CopyMetadata(IReadOnlyDictionary<string, string>? metadata)
    {
        if (metadata is null || metadata.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        return metadata
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Key))
            .ToDictionary(
                pair => pair.Key.Trim(),
                pair => pair.Value,
                StringComparer.OrdinalIgnoreCase);
    }
}
