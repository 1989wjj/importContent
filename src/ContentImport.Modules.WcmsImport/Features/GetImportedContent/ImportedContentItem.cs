namespace ContentImport.Modules.WcmsImport.Features.GetImportedContent;

public sealed record ImportedContentItem(
    string Id,
    string SourceSystem,
    string ExternalId,
    string ContentType,
    string Title,
    string? Slug,
    DateTimeOffset ImportedAtUtc,
    IReadOnlyDictionary<string, string> Metadata);
