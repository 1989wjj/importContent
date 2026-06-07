using ContentImport.Modules.WcmsImport.Domain;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class DomainContentTests
{
    [Test]
    public void ContentId_normalizes_source_system_and_keeps_external_reference()
    {
        ContentId contentId = ContentId.FromExternalReference(" Legacy-WCMS ", " external-1 ");

        Assert.That(contentId.ToString(), Is.EqualTo("legacy-wcms:external-1"));
    }

    [TestCase("")]
    [TestCase(" ")]
    public void ContentId_rejects_missing_source_system(string sourceSystem)
    {
        Assert.Throws<ArgumentException>(() =>
            ContentId.FromExternalReference(sourceSystem, "external-1"));
    }

    [TestCase("")]
    [TestCase(" ")]
    public void ContentId_rejects_missing_external_id(string externalId)
    {
        Assert.Throws<ArgumentException>(() =>
            ContentId.FromExternalReference("legacy-wcms", externalId));
    }

    [Test]
    public void ImportedFrom_creates_immutable_content_item_with_copied_metadata()
    {
        var metadata = new Dictionary<string, string>
        {
            [" Author "] = "Editorial"
        };

        ContentItem contentItem = ContentItem.ImportedFrom(
            " legacy-wcms ",
            " external-1 ",
            " Article ",
            " Imported title ",
            "Imported body",
            " imported-title ",
            new Uri("https://legacy.example.test/content/1"),
            metadata,
            new DateTimeOffset(2026, 6, 5, 0, 0, 0, TimeSpan.Zero));

        metadata["Author"] = "Changed after import";

        Assert.Multiple(() =>
        {
            Assert.That(contentItem.Id.ToString(), Is.EqualTo("legacy-wcms:external-1"));
            Assert.That(contentItem.SourceSystem, Is.EqualTo("legacy-wcms"));
            Assert.That(contentItem.ExternalId, Is.EqualTo("external-1"));
            Assert.That(contentItem.ContentType, Is.EqualTo("Article"));
            Assert.That(contentItem.Title, Is.EqualTo("Imported title"));
            Assert.That(contentItem.Body, Is.EqualTo("Imported body"));
            Assert.That(contentItem.Slug, Is.EqualTo("imported-title"));
            Assert.That(contentItem.Metadata["Author"], Is.EqualTo("Editorial"));
        });
    }

    [Test]
    public void ImportedFrom_converts_blank_slug_and_missing_metadata_to_empty_values()
    {
        ContentItem contentItem = ContentItem.ImportedFrom(
            "legacy-wcms",
            "external-1",
            "Article",
            "Imported title",
            "Imported body",
            " ",
            null,
            null,
            DateTimeOffset.UtcNow);

        Assert.Multiple(() =>
        {
            Assert.That(contentItem.Slug, Is.Null);
            Assert.That(contentItem.SourceUri, Is.Null);
            Assert.That(contentItem.Metadata, Is.Empty);
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    public void ImportedFrom_rejects_missing_content_type(string contentType)
    {
        Assert.Throws<ArgumentException>(() => ContentItem.ImportedFrom(
            "legacy-wcms",
            "external-1",
            contentType,
            "Imported title",
            "Imported body",
            null,
            null,
            null,
            DateTimeOffset.UtcNow));
    }

    [TestCase("")]
    [TestCase(" ")]
    public void ImportedFrom_rejects_missing_title(string title)
    {
        Assert.Throws<ArgumentException>(() => ContentItem.ImportedFrom(
            "legacy-wcms",
            "external-1",
            "Article",
            title,
            "Imported body",
            null,
            null,
            null,
            DateTimeOffset.UtcNow));
    }

    [TestCase("")]
    [TestCase(" ")]
    public void ImportedFrom_rejects_missing_body(string body)
    {
        Assert.Throws<ArgumentException>(() => ContentItem.ImportedFrom(
            "legacy-wcms",
            "external-1",
            "Article",
            "Imported title",
            body,
            null,
            null,
            null,
            DateTimeOffset.UtcNow));
    }
}
