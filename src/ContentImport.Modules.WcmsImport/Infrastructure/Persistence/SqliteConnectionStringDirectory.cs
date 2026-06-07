namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

internal static class SqliteConnectionStringDirectory
{
    public static void EnsureDatabaseDirectoryExists(string connectionString)
    {
        string? dataSource = ReadDataSource(connectionString);

        if (string.IsNullOrWhiteSpace(dataSource)
            || string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string fullPath = Path.GetFullPath(dataSource);
        string? directory = Path.GetDirectoryName(fullPath);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static string? ReadDataSource(string connectionString)
    {
        foreach (string segment in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int separator = segment.IndexOf('=');

            if (separator <= 0)
            {
                continue;
            }

            string key = segment[..separator].Trim();

            if (string.Equals(key, "Data Source", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "DataSource", StringComparison.OrdinalIgnoreCase))
            {
                return segment[(separator + 1)..].Trim();
            }
        }

        return null;
    }
}
