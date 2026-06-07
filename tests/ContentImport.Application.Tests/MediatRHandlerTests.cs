using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Features.GetImportedContent;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class MediatRHandlerTests
{
    [Test]
    public async Task StartContentImportCommandHandler_delegates_to_import_service()
    {
        var service = new RecordingContentImportService();
        var handler = new StartContentImportCommandHandler(service);

        ImportRunSummary summary = await handler.Handle(
            new StartContentImportCommand("legacy-wcms", 6, 12),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(service.CapturedRequest, Is.Not.Null);
            Assert.That(service.CapturedRequest!.SourceSystem, Is.EqualTo("legacy-wcms"));
            Assert.That(service.CapturedRequest.MaxDegreeOfParallelism, Is.EqualTo(6));
            Assert.That(service.CapturedRequest.FailureReportLimit, Is.EqualTo(12));
            Assert.That(summary.ImportRunId, Is.EqualTo(service.Summary.ImportRunId));
        });
    }

    [Test]
    public async Task StartContentImportFromFileCommandHandler_streams_uploaded_file_into_import_service()
    {
        var service = new RecordingContentImportService();
        var reader = new StubUploadedContentFileReader(CreateItems(2));
        var handler = new StartContentImportFromFileCommandHandler(service, reader);
        using var stream = new MemoryStream([1, 2, 3]);

        ImportRunSummary summary = await handler.Handle(
            new StartContentImportFromFileCommand(
                "legacy-upload",
                3,
                10,
                "export.json",
                "application/json",
                stream.Length,
                stream),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(reader.CapturedStream, Is.SameAs(stream));
            Assert.That(reader.CapturedFileName, Is.EqualTo("export.json"));
            Assert.That(service.CapturedRequest, Is.Not.Null);
            Assert.That(service.CapturedRequest!.SourceSystem, Is.EqualTo("legacy-upload"));
            Assert.That(service.CapturedRequest.MaxDegreeOfParallelism, Is.EqualTo(3));
            Assert.That(service.CapturedRequest.FailureReportLimit, Is.EqualTo(10));
            Assert.That(service.CapturedUploadedItems, Has.Count.EqualTo(2));
            Assert.That(summary.ImportRunId, Is.EqualTo(service.Summary.ImportRunId));
        });
    }

    [Test]
    public async Task GetImportedContentQueryHandler_delegates_to_reader()
    {
        var expectedContent = new[]
        {
            new ImportedContentItem(
                "legacy-wcms:external-1",
                "legacy-wcms",
                "external-1",
                "Article",
                "Imported title",
                "imported-title",
                DateTimeOffset.UtcNow,
                new Dictionary<string, string>())
        };
        var reader = new StubImportedContentReader(expectedContent);
        var handler = new GetImportedContentQueryHandler(reader);

        IReadOnlyCollection<ImportedContentItem> content = await handler.Handle(
            new GetImportedContentQuery(),
            CancellationToken.None);

        Assert.That(content, Is.EqualTo(expectedContent));
    }

    private sealed class RecordingContentImportService : IContentImportService
    {
        public ImportRunSummary Summary { get; } = new(
            Guid.NewGuid(),
            "legacy-wcms",
            1,
            0,
            new Dictionary<string, int> { ["Article"] = 1 },
            [],
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        public ContentImportRequest? CapturedRequest { get; private set; }

        public IReadOnlyCollection<ExternalContentItem> CapturedUploadedItems { get; private set; } = [];

        public Task<ImportRunSummary> ImportAsync(
            ContentImportRequest request,
            CancellationToken cancellationToken = default)
        {
            CapturedRequest = request;
            return Task.FromResult(Summary);
        }

        public async Task<ImportRunSummary> ImportAsync(
            ContentImportRequest request,
            IAsyncEnumerable<ExternalContentItem> content,
            CancellationToken cancellationToken = default)
        {
            CapturedRequest = request;

            var uploadedItems = new List<ExternalContentItem>();

            await foreach (ExternalContentItem item in content.WithCancellation(cancellationToken))
            {
                uploadedItems.Add(item);
            }

            CapturedUploadedItems = uploadedItems;

            return Summary;
        }
    }

    private sealed class StubImportedContentReader : IImportedContentReader
    {
        private readonly IReadOnlyCollection<ImportedContentItem> _content;

        public StubImportedContentReader(IReadOnlyCollection<ImportedContentItem> content)
        {
            _content = content;
        }

        public Task<IReadOnlyCollection<ImportedContentItem>> ReadImportedContentAsync(
            CancellationToken cancellationToken)
        {
            return Task.FromResult(_content);
        }
    }

    private static IReadOnlyList<ExternalContentItem> CreateItems(int count)
    {
        return Enumerable.Range(1, count)
            .Select(index => new ExternalContentItem
            {
                ExternalId = $"external-{index}",
                ContentType = "Article",
                Title = $"Uploaded content {index}",
                Body = $"Body {index}."
            })
            .ToArray();
    }

    private sealed class StubUploadedContentFileReader : IUploadedContentFileReader
    {
        private readonly IReadOnlyList<ExternalContentItem> _items;

        public StubUploadedContentFileReader(IReadOnlyList<ExternalContentItem> items)
        {
            _items = items;
        }

        public Stream? CapturedStream { get; private set; }

        public string? CapturedFileName { get; private set; }

        public async IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
            Stream fileContent,
            string fileName,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            CapturedStream = fileContent;
            CapturedFileName = fileName;

            foreach (ExternalContentItem item in _items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return item;
            }
        }
    }
}
