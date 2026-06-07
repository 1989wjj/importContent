using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Persistence;

public sealed class WcmsImportDatabaseInitializer : IHostedService
{
    private readonly IDbContextFactory<WcmsImportDbContext> _dbContextFactory;
    private readonly ILogger<WcmsImportDatabaseInitializer> _logger;
    private readonly WcmsImportPersistenceOptions _options;

    public WcmsImportDatabaseInitializer(
        IDbContextFactory<WcmsImportDbContext> dbContextFactory,
        IOptions<WcmsImportPersistenceOptions> options,
        ILogger<WcmsImportDatabaseInitializer> logger)
    {
        _dbContextFactory = dbContextFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        SqliteConnectionStringDirectory.EnsureDatabaseDirectoryExists(_options.SqliteConnectionString);

        await using WcmsImportDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);

        _logger.LogInformation(
            "WCMS import SQLite database is ready using connection string '{ConnectionString}'.",
            _options.SqliteConnectionString);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
