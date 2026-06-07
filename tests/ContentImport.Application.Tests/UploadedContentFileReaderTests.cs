using System.Text;
using System.Text.Json;
using System.IO.Compression;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Infrastructure.ContentSources;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class UploadedContentFileReaderTests
{
    [Test]
    public async Task ReadContentAsync_streams_json_items_from_uploaded_file()
    {
        const string json = """
            [
              {
                "externalId": "uploaded-1",
                "contentType": "Article",
                "title": "Uploaded article",
                "body": "Imported from a multipart file.",
                "slug": "uploaded-article",
                "metadata": {
                  "locale": "en"
                }
              },
              {
                "externalId": "uploaded-2",
                "contentType": "LandingPage",
                "title": "Uploaded page",
                "body": "Second uploaded item."
              }
            ]
            """;
        var reader = new UploadedContentFileReader();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        var items = new List<ExternalContentItem>();

        await foreach (var item in reader.ReadContentAsync(stream, "content-export.json", CancellationToken.None))
        {
            items.Add(item);
        }

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Count.EqualTo(2));
            Assert.That(items[0].ExternalId, Is.EqualTo("uploaded-1"));
            Assert.That(items[0].Metadata["locale"], Is.EqualTo("en"));
            Assert.That(items[1].ContentType, Is.EqualTo("LandingPage"));
        });
    }

    [Test]
    public async Task ReadContentAsync_streams_csv_items_from_uploaded_file()
    {
        const string csv = """
            externalId,contentType,title,body,slug,sourceUri,metadata.locale,author
            csv-1,Article,"CSV title","Body, with comma",csv-title,https://legacy.example.test/csv-1,en,Ada
            csv-2,LandingPage,CSV page,Second body,,,Grace
            """;
        var reader = new UploadedContentFileReader();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        var items = new List<ExternalContentItem>();

        await foreach (ExternalContentItem item in reader.ReadContentAsync(stream, "content-export.csv", CancellationToken.None))
        {
            items.Add(item);
        }

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Count.EqualTo(2));
            Assert.That(items[0].ExternalId, Is.EqualTo("csv-1"));
            Assert.That(items[0].Body, Is.EqualTo("Body, with comma"));
            Assert.That(items[0].SourceUri, Is.EqualTo(new Uri("https://legacy.example.test/csv-1")));
            Assert.That(items[0].Metadata["locale"], Is.EqualTo("en"));
            Assert.That(items[0].Metadata["author"], Is.EqualTo("Ada"));
            Assert.That(items[1].Slug, Is.Null);
        });
    }

    [Test]
    public async Task ReadContentAsync_streams_excel_items_from_first_worksheet()
    {
        var reader = new UploadedContentFileReader();
        using MemoryStream stream = CreateWorkbook(
            ["externalId", "contentType", "title", "body", "slug", "sourceUri", "metadata.locale"],
            [
                ["xlsx-1", "Article", "Excel article", "Imported from Excel.", "excel-article", "https://legacy.example.test/xlsx-1", "en"],
                ["xlsx-2", "LandingPage", "Excel page", "Second Excel row.", "", "", "ms"]
            ]);

        var items = new List<ExternalContentItem>();

        await foreach (ExternalContentItem item in reader.ReadContentAsync(stream, "content-export.xlsx", CancellationToken.None))
        {
            items.Add(item);
        }

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Count.EqualTo(2));
            Assert.That(items[0].ExternalId, Is.EqualTo("xlsx-1"));
            Assert.That(items[0].Slug, Is.EqualTo("excel-article"));
            Assert.That(items[0].Metadata["locale"], Is.EqualTo("en"));
            Assert.That(items[1].ContentType, Is.EqualTo("LandingPage"));
            Assert.That(items[1].SourceUri, Is.Null);
        });
    }

    [Test]
    public void ReadContentAsync_throws_json_exception_for_malformed_uploaded_file()
    {
        var reader = new UploadedContentFileReader();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("[{\"externalId\":\"broken\"}"));

        Assert.That(
            async () =>
            {
                await foreach (var _ in reader.ReadContentAsync(stream, "content-export.json", CancellationToken.None))
                {
                }
            },
            Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void ReadContentAsync_rejects_tabular_exports_without_required_headers()
    {
        const string csv = """
            id,type,title
            csv-1,Article,Missing body
            """;
        var reader = new UploadedContentFileReader();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        Assert.That(
            async () =>
            {
                await foreach (var _ in reader.ReadContentAsync(stream, "content-export.csv", CancellationToken.None))
                {
                }
            },
            Throws.InstanceOf<FormatException>());
    }

    private static MemoryStream CreateWorkbook(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(
                archive,
                "[Content_Types].xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            WriteEntry(
                archive,
                "_rels/.rels",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            WriteEntry(
                archive,
                "xl/workbook.xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets>
                    <sheet name="Export" sheetId="1" r:id="rId1"/>
                  </sheets>
                </workbook>
                """);
            WriteEntry(
                archive,
                "xl/_rels/workbook.xml.rels",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            WriteEntry(archive, "xl/worksheets/sheet1.xml", CreateWorksheet(headers, rows));
        }

        stream.Position = 0;

        return stream;
    }

    private static string CreateWorksheet(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""");
        builder.AppendLine("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        builder.AppendLine("<sheetData>");
        AppendWorksheetRow(builder, 1, headers);

        for (var index = 0; index < rows.Count; index++)
        {
            AppendWorksheetRow(builder, index + 2, rows[index]);
        }

        builder.AppendLine("</sheetData>");
        builder.AppendLine("</worksheet>");

        return builder.ToString();
    }

    private static void AppendWorksheetRow(
        StringBuilder builder,
        int rowNumber,
        IReadOnlyList<string> values)
    {
        builder.Append($"""<row r="{rowNumber}">""");

        for (var index = 0; index < values.Count; index++)
        {
            builder.Append($"""<c r="{ColumnName(index)}{rowNumber}" t="inlineStr"><is><t>""");
            builder.Append(System.Security.SecurityElement.Escape(values[index]));
            builder.Append("</t></is></c>");
        }

        builder.AppendLine("</row>");
    }

    private static string ColumnName(int index)
    {
        var name = new StringBuilder();
        var number = index + 1;

        while (number > 0)
        {
            number--;
            name.Insert(0, (char)('A' + number % 26));
            number /= 26;
        }

        return name.ToString();
    }

    private static void WriteEntry(
        ZipArchive archive,
        string path,
        string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(path);

        using Stream stream = entry.Open();
        using var writer = new StreamWriter(stream, Encoding.UTF8);
        writer.Write(content);
    }
}
