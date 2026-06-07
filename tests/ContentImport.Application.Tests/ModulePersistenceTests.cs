using ContentImport.Modules.WcmsImport.Domain;
using ContentImport.Modules.WcmsImport.Features.GetImportedContent;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class ModulePersistenceTests
{
    [Test]
    public async Task InMemoryContentStore_upserts_and_reads_content_in_stable_order()
    {
        var store = new InMemoryContentStore();

        await store.UpsertAsync(CreateContent("product-1", "ProductPage", "Starter"), CancellationToken.None);
        await store.UpsertAsync(CreateContent("article-1", "Article", "Welcome"), CancellationToken.None);
        await store.UpsertAsync(CreateContent("article-2", "Article", "About imports"), CancellationToken.None);

        IReadOnlyCollection<ImportedContentItem> content = await store.ReadImportedContentAsync(CancellationToken.None);

        Assert.That(
            content.Select(item => item.Title),
            Is.EqualTo(new[] { "About imports", "Welcome", "Starter" }));
    }

    [Test]
    public void InMemoryContentStore_honors_cancellation_on_write()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        var store = new InMemoryContentStore();

        Assert.That(
            async () => await store.UpsertAsync(CreateContent("article-1", "Article", "Welcome"), cancellationTokenSource.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void InMemoryContentStore_honors_cancellation_on_read()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        var store = new InMemoryContentStore();

        Assert.That(
            async () => await store.ReadImportedContentAsync(cancellationTokenSource.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task SqliteContentStore_upserts_and_reads_content_from_durable_database()
    {
        string connectionString = CreateSqliteConnectionString("wcms-import");
        DbContextOptions<WcmsImportDbContext> options = new DbContextOptionsBuilder<WcmsImportDbContext>()
            .UseSqlite(connectionString)
            .Options;
        var factory = new StaticDbContextFactory<WcmsImportDbContext>(
            options,
            dbOptions => new WcmsImportDbContext(dbOptions));

        await using (WcmsImportDbContext setupContext = factory.CreateDbContext())
        {
            await setupContext.Database.EnsureCreatedAsync();
        }

        var store = new SqliteContentStore(factory);
        await store.UpsertAsync(
            CreateContent("article-1", "Article", "Welcome", new Dictionary<string, string> { ["locale"] = "en" }),
            CancellationToken.None);
        await store.UpsertAsync(CreateContent("product-1", "ProductPage", "Starter"), CancellationToken.None);
        await store.UpsertAsync(
            CreateContent("article-1", "Article", "Welcome updated", new Dictionary<string, string> { ["locale"] = "ms" }),
            CancellationToken.None);

        IReadOnlyCollection<ImportedContentItem> content = await store.ReadImportedContentAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(content, Has.Count.EqualTo(2));
            Assert.That(content.Select(item => item.Title), Is.EqualTo(new[] { "Welcome updated", "Starter" }));
            Assert.That(content.Single(item => item.ExternalId == "article-1").Metadata["locale"], Is.EqualTo("ms"));
        });
    }

    [Test]
    public async Task WcmsImportDatabaseInitializer_creates_sqlite_database()
    {
        string connectionString = CreateSqliteConnectionString("wcms-init");
        string databasePath = ReadSqliteDatabasePath(connectionString);
        DbContextOptions<WcmsImportDbContext> options = new DbContextOptionsBuilder<WcmsImportDbContext>()
            .UseSqlite(connectionString)
            .Options;
        var factory = new StaticDbContextFactory<WcmsImportDbContext>(
            options,
            dbOptions => new WcmsImportDbContext(dbOptions));
        var initializer = new WcmsImportDatabaseInitializer(
            factory,
            Options.Create(new WcmsImportPersistenceOptions
            {
                SqliteConnectionString = connectionString
            }),
            NullLogger<WcmsImportDatabaseInitializer>.Instance);

        await initializer.StartAsync(CancellationToken.None);
        await initializer.StopAsync(CancellationToken.None);

        Assert.That(File.Exists(databasePath), Is.True);
    }

    [Test]
    public void WcmsImportPersistenceOptions_detects_sqlite_provider_case_insensitively()
    {
        var sqliteOptions = new WcmsImportPersistenceOptions { Provider = "sqlite" };
        var inMemoryOptions = new WcmsImportPersistenceOptions { Provider = "InMemory" };

        Assert.Multiple(() =>
        {
            Assert.That(sqliteOptions.UseSqlite, Is.True);
            Assert.That(inMemoryOptions.UseSqlite, Is.False);
        });
    }

    [Test]
    public void Request_and_response_records_expose_expected_values()
    {
        var request = new StartImportRequest("legacy-wcms", 3, 7);
        var query = new GetImportedContentQuery();
        var imported = new ImportedContentItem(
            "legacy-wcms:article-1",
            "legacy-wcms",
            "article-1",
            "Article",
            "Welcome",
            "welcome",
            DateTimeOffset.UtcNow,
            new Dictionary<string, string> { ["language"] = "en" });

        Assert.Multiple(() =>
        {
            Assert.That(request.SourceSystem, Is.EqualTo("legacy-wcms"));
            Assert.That(request.MaxDegreeOfParallelism, Is.EqualTo(3));
            Assert.That(request.FailureReportLimit, Is.EqualTo(7));
            Assert.That(query, Is.EqualTo(new GetImportedContentQuery()));
            Assert.That(imported.Id, Is.EqualTo("legacy-wcms:article-1"));
            Assert.That(imported.Metadata["language"], Is.EqualTo("en"));
        });
    }

    private static ContentItem CreateContent(
        string externalId,
        string contentType,
        string title,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        return ContentItem.ImportedFrom(
            "legacy-wcms",
            externalId,
            contentType,
            title,
            "Imported body",
            title.ToLowerInvariant().Replace(' ', '-'),
            null,
            metadata ?? new Dictionary<string, string>(),
            new DateTimeOffset(2026, 6, 5, 0, 0, 0, TimeSpan.Zero));
    }

    private static string CreateSqliteConnectionString(string prefix)
    {
        string directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, "sqlite-tests");
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, $"{prefix}-{Guid.NewGuid():N}.db");

        return $"Data Source={databasePath};Cache=Shared;Default Timeout=30";
    }

    private static string ReadSqliteDatabasePath(string connectionString)
    {
        string segment = connectionString
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Single(part => part.TrimStart().StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase));

        return segment[(segment.IndexOf('=') + 1)..];
    }
}
