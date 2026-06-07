using Microsoft.EntityFrameworkCore;

namespace ContentImport.Modules.WcmsImport.Tests;

internal sealed class StaticDbContextFactory<TContext> : IDbContextFactory<TContext>
    where TContext : DbContext
{
    private readonly DbContextOptions<TContext> _options;
    private readonly Func<DbContextOptions<TContext>, TContext> _createDbContext;

    public StaticDbContextFactory(
        DbContextOptions<TContext> options,
        Func<DbContextOptions<TContext>, TContext> createDbContext)
    {
        _options = options;
        _createDbContext = createDbContext;
    }

    public TContext CreateDbContext()
    {
        return _createDbContext(_options);
    }
}
