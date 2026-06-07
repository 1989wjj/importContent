using ContentImport.ReceiverDashboard.Options;
using ContentImport.ReceiverDashboard.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContentImport.ReceiverDashboard.Persistence;

public sealed class ReceiverDashboardDatabaseInitializer : IHostedService
{
    private readonly IDbContextFactory<ReceiverDashboardDbContext> _dbContextFactory;
    private readonly ILogger<ReceiverDashboardDatabaseInitializer> _logger;
    private readonly ReceiverOptions _options;
    private readonly ImportPerformanceStore _store;

    public ReceiverDashboardDatabaseInitializer(
        IDbContextFactory<ReceiverDashboardDbContext> dbContextFactory,
        IOptions<ReceiverOptions> options,
        ImportPerformanceStore store,
        ILogger<ReceiverDashboardDatabaseInitializer> logger)
    {
        _dbContextFactory = dbContextFactory;
        _options = options.Value;
        _store = store;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        SqliteConnectionStringDirectory.EnsureDatabaseDirectoryExists(_options.SqliteConnectionString);

        await using ReceiverDashboardDbContext dbContext =
            await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
        int loadedCount = await _store.LoadPersistedRunsAsync(cancellationToken);

        _logger.LogInformation(
            "Receiver dashboard SQLite database is ready. Loaded {LoadedCount} persisted import events.",
            loadedCount);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
