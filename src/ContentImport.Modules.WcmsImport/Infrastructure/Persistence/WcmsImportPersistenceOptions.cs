namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

public sealed class WcmsImportPersistenceOptions
{
    public const string SectionName = "Persistence";

    public string Provider { get; init; } = "Sqlite";

    public string SqliteConnectionString { get; init; } =
        "Data Source=App_Data/content-import.db;Cache=Shared;Default Timeout=30";

    public bool UseSqlite =>
        string.Equals(Provider, "Sqlite", StringComparison.OrdinalIgnoreCase);
}
