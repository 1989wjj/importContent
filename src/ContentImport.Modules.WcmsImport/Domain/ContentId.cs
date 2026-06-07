namespace ContentImport.Modules.WcmsImport.Domain;

public readonly record struct ContentId(string Value)
{
    public static ContentId FromExternalReference(string sourceSystem, string externalId)
    {
        if (string.IsNullOrWhiteSpace(sourceSystem))
        {
            throw new ArgumentException("Source system is required.", nameof(sourceSystem));
        }

        if (string.IsNullOrWhiteSpace(externalId))
        {
            throw new ArgumentException("External id is required.", nameof(externalId));
        }

        return new ContentId($"{Normalize(sourceSystem)}:{externalId.Trim()}");
    }

    public override string ToString() => Value;

    private static string Normalize(string value) => value.Trim().ToLowerInvariant();
}
