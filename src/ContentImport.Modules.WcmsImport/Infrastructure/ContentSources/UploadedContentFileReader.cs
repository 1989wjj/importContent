using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Xml;
using ContentImport.Modules.WcmsImport.Abstractions;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;
using ContentImport.Modules.WcmsImport.Infrastructure.Serialization;

namespace ContentImport.Modules.WcmsImport.Infrastructure.ContentSources;

public sealed class UploadedContentFileReader : IUploadedContentFileReader
{
    private const string WorkbookPath = "xl/workbook.xml";
    private const string WorkbookRelationshipsPath = "xl/_rels/workbook.xml.rels";
    private const string DefaultWorksheetPath = "xl/worksheets/sheet1.xml";
    private const string SharedStringsPath = "xl/sharedStrings.xml";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public IAsyncEnumerable<ExternalContentItem> ReadContentAsync(
        Stream fileContent,
        string fileName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileContent);

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new InvalidDataException("Uploaded file name is required.");
        }

        string extension = Path.GetExtension(fileName);

        return extension.ToLowerInvariant() switch
        {
            UploadedContentFileFormats.JsonExtension => ReadJsonAsync(fileContent, cancellationToken),
            UploadedContentFileFormats.CsvExtension => ReadCsvAsync(fileContent, cancellationToken),
            UploadedContentFileFormats.ExcelWorkbookExtension => ReadExcelWorkbookAsync(fileContent, cancellationToken),
            _ => throw new NotSupportedException(
                $"Unsupported file extension '{extension}'. Supported formats: {UploadedContentFileFormats.SupportedFileDescription}.")
        };
    }

    private static async IAsyncEnumerable<ExternalContentItem> ReadJsonAsync(
        Stream fileContent,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IAsyncEnumerable<ExternalContentItem?> items =
            JsonSerializer.DeserializeAsyncEnumerable<ExternalContentItem>(
                fileContent,
                JsonDefaults.Options,
                cancellationToken);

        await foreach (ExternalContentItem? item in items.WithCancellation(cancellationToken))
        {
            if (item is not null)
            {
                yield return item;
            }
        }
    }

    private static async IAsyncEnumerable<ExternalContentItem> ReadCsvAsync(
        Stream fileContent,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            fileContent,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true);

        string[]? headerRow = await ReadCsvRecordAsync(reader, cancellationToken);

        if (headerRow is null)
        {
            throw new FormatException("CSV exports must include a header row.");
        }

        TabularContentHeader header = TabularContentHeader.From(headerRow);
        var rowNumber = 1;

        while (await ReadCsvRecordAsync(reader, cancellationToken) is { } row)
        {
            rowNumber++;

            if (IsEmptyRow(row))
            {
                continue;
            }

            yield return header.ToExternalContentItem(row, rowNumber);
        }
    }

    private static async Task<string[]?> ReadCsvRecordAsync(
        StreamReader reader,
        CancellationToken cancellationToken)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var buffer = new char[1];
        var inQuotes = false;
        var sawAnyCharacter = false;

        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(0, 1), cancellationToken);

            if (read == 0)
            {
                if (inQuotes)
                {
                    throw new FormatException("CSV export contains an unterminated quoted field.");
                }

                if (!sawAnyCharacter && fields.Count == 0 && field.Length == 0)
                {
                    return null;
                }

                fields.Add(field.ToString());

                return fields.ToArray();
            }

            sawAnyCharacter = true;
            char current = buffer[0];

            if (inQuotes)
            {
                if (current == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        _ = await reader.ReadAsync(buffer.AsMemory(0, 1), cancellationToken);
                        field.Append('"');
                    }
                    else
                    {
                        inQuotes = false;
                    }

                    continue;
                }

                field.Append(current);
                continue;
            }

            if (current == '"' && field.Length == 0)
            {
                inQuotes = true;
                continue;
            }

            if (current == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
                continue;
            }

            if (current == '\n')
            {
                fields.Add(field.ToString());
                return fields.ToArray();
            }

            if (current == '\r')
            {
                if (reader.Peek() == '\n')
                {
                    _ = await reader.ReadAsync(buffer.AsMemory(0, 1), cancellationToken);
                }

                fields.Add(field.ToString());
                return fields.ToArray();
            }

            field.Append(current);
        }
    }

    private static async IAsyncEnumerable<ExternalContentItem> ReadExcelWorkbookAsync(
        Stream fileContent,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using MemoryStream? bufferedWorkbook = await BufferIfNeededAsync(fileContent, cancellationToken);
        Stream workbookStream = bufferedWorkbook ?? fileContent;

        if (workbookStream.CanSeek)
        {
            workbookStream.Position = 0;
        }

        using var archive = new ZipArchive(workbookStream, ZipArchiveMode.Read, leaveOpen: true);
        string worksheetPath = ResolveFirstWorksheetPath(archive);
        ZipArchiveEntry worksheetEntry = archive.GetEntry(worksheetPath)
            ?? throw new InvalidDataException($"Excel workbook does not contain worksheet '{worksheetPath}'.");
        IReadOnlyList<string> sharedStrings = ReadSharedStrings(archive);

        using Stream worksheetStream = worksheetEntry.Open();
        using XmlReader reader = XmlReader.Create(worksheetStream, CreateSafeXmlReaderSettings());

        TabularContentHeader? header = null;
        var physicalRowNumber = 0;

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader is not { NodeType: XmlNodeType.Element, LocalName: "row" })
            {
                continue;
            }

            physicalRowNumber++;
            int rowNumber = TryReadRowNumber(reader, physicalRowNumber);
            SortedDictionary<int, string> rowValues = ReadExcelRow(reader, sharedStrings);

            if (rowValues.Count == 0 || IsEmptyRow(rowValues.Values))
            {
                continue;
            }

            string[] denseRow = ToDenseRow(rowValues);

            if (header is null)
            {
                header = TabularContentHeader.From(denseRow);
                continue;
            }

            yield return header.ToExternalContentItem(denseRow, rowNumber);
            await Task.Yield();
        }

        if (header is null)
        {
            throw new FormatException("Excel exports must include a header row in the first worksheet.");
        }
    }

    private static async Task<MemoryStream?> BufferIfNeededAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        if (stream.CanSeek)
        {
            return null;
        }

        var buffered = new MemoryStream();

        try
        {
            await stream.CopyToAsync(buffered, cancellationToken);
            buffered.Position = 0;

            return buffered;
        }
        catch
        {
            await buffered.DisposeAsync();
            throw;
        }
    }

    private static string ResolveFirstWorksheetPath(ZipArchive archive)
    {
        string? relationshipId = ReadFirstSheetRelationshipId(archive);

        if (relationshipId is null)
        {
            return DefaultWorksheetPath;
        }

        string? target = ReadWorkbookRelationshipTarget(archive, relationshipId);

        return target is null
            ? DefaultWorksheetPath
            : NormalizeWorkbookTarget(target);
    }

    private static string? ReadFirstSheetRelationshipId(ZipArchive archive)
    {
        ZipArchiveEntry? workbookEntry = archive.GetEntry(WorkbookPath);

        if (workbookEntry is null)
        {
            return null;
        }

        using Stream stream = workbookEntry.Open();
        using XmlReader reader = XmlReader.Create(stream, CreateSafeXmlReaderSettings());

        while (reader.Read())
        {
            if (reader is { NodeType: XmlNodeType.Element, LocalName: "sheet" })
            {
                return reader.GetAttribute("id", RelationshipsNamespace);
            }
        }

        return null;
    }

    private static string? ReadWorkbookRelationshipTarget(
        ZipArchive archive,
        string relationshipId)
    {
        ZipArchiveEntry? relationshipsEntry = archive.GetEntry(WorkbookRelationshipsPath);

        if (relationshipsEntry is null)
        {
            return null;
        }

        using Stream stream = relationshipsEntry.Open();
        using XmlReader reader = XmlReader.Create(stream, CreateSafeXmlReaderSettings());

        while (reader.Read())
        {
            if (reader is { NodeType: XmlNodeType.Element, LocalName: "Relationship" }
                && string.Equals(reader.GetAttribute("Id"), relationshipId, StringComparison.Ordinal))
            {
                return reader.GetAttribute("Target");
            }
        }

        return null;
    }

    private static string NormalizeWorkbookTarget(string target)
    {
        string normalized = target.Replace('\\', '/');

        if (normalized.StartsWith('/'))
        {
            return normalized.TrimStart('/');
        }

        if (normalized.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        return $"xl/{normalized}";
    }

    private static IReadOnlyList<string> ReadSharedStrings(ZipArchive archive)
    {
        ZipArchiveEntry? sharedStringsEntry = archive.GetEntry(SharedStringsPath);

        if (sharedStringsEntry is null)
        {
            return [];
        }

        using Stream stream = sharedStringsEntry.Open();
        using XmlReader reader = XmlReader.Create(stream, CreateSafeXmlReaderSettings());
        var sharedStrings = new List<string>();
        StringBuilder? currentString = null;

        while (reader.Read())
        {
            if (reader is { NodeType: XmlNodeType.Element, LocalName: "si" })
            {
                currentString = new StringBuilder();
                continue;
            }

            if (reader is { NodeType: XmlNodeType.Element, LocalName: "t" } && currentString is not null)
            {
                currentString.Append(reader.ReadElementContentAsString());
                continue;
            }

            if (reader is { NodeType: XmlNodeType.EndElement, LocalName: "si" } && currentString is not null)
            {
                sharedStrings.Add(currentString.ToString());
                currentString = null;
            }
        }

        return sharedStrings;
    }

    private static SortedDictionary<int, string> ReadExcelRow(
        XmlReader rowReader,
        IReadOnlyList<string> sharedStrings)
    {
        var values = new SortedDictionary<int, string>();
        var fallbackColumnIndex = 0;

        using XmlReader reader = rowReader.ReadSubtree();
        _ = reader.Read();

        while (reader.Read())
        {
            if (reader is not { NodeType: XmlNodeType.Element, LocalName: "c" })
            {
                continue;
            }

            int columnIndex = TryReadColumnIndex(reader.GetAttribute("r"), fallbackColumnIndex);
            fallbackColumnIndex = Math.Max(fallbackColumnIndex, columnIndex + 1);
            values[columnIndex] = ReadExcelCellValue(reader, sharedStrings);
        }

        return values;
    }

    private static string ReadExcelCellValue(
        XmlReader cellReader,
        IReadOnlyList<string> sharedStrings)
    {
        string cellType = cellReader.GetAttribute("t") ?? string.Empty;
        var rawValue = new StringBuilder();

        using XmlReader reader = cellReader.ReadSubtree();
        _ = reader.Read();

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && (reader.LocalName == "v" || reader.LocalName == "t"))
            {
                rawValue.Append(reader.ReadElementContentAsString());
            }
        }

        string value = rawValue.ToString();

        if (!string.Equals(cellType, "s", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int sharedStringIndex)
            || sharedStringIndex < 0
            || sharedStringIndex >= sharedStrings.Count)
        {
            throw new FormatException($"Excel workbook references missing shared string index '{value}'.");
        }

        return sharedStrings[sharedStringIndex];
    }

    private static int TryReadColumnIndex(string? cellReference, int fallbackColumnIndex)
    {
        if (string.IsNullOrWhiteSpace(cellReference))
        {
            return fallbackColumnIndex;
        }

        var columnNumber = 0;

        foreach (char character in cellReference)
        {
            if (!char.IsLetter(character))
            {
                break;
            }

            columnNumber = (columnNumber * 26) + char.ToUpperInvariant(character) - 'A' + 1;
        }

        return columnNumber == 0
            ? fallbackColumnIndex
            : columnNumber - 1;
    }

    private static int TryReadRowNumber(XmlReader reader, int fallbackRowNumber)
    {
        return int.TryParse(
            reader.GetAttribute("r"),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int rowNumber)
            ? rowNumber
            : fallbackRowNumber;
    }

    private static string[] ToDenseRow(SortedDictionary<int, string> rowValues)
    {
        string[] denseRow = Enumerable
            .Repeat(string.Empty, rowValues.Keys.Max() + 1)
            .ToArray();

        foreach ((int index, string value) in rowValues)
        {
            denseRow[index] = value;
        }

        return denseRow;
    }

    private static XmlReaderSettings CreateSafeXmlReaderSettings()
    {
        return new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            IgnoreWhitespace = true,
            XmlResolver = null
        };
    }

    private static bool IsEmptyRow(IEnumerable<string> row)
    {
        return row.All(string.IsNullOrWhiteSpace);
    }

    private sealed class TabularContentHeader
    {
        private static readonly IReadOnlyDictionary<string, string> ColumnAliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["externalid"] = "externalId",
                ["externalidentifier"] = "externalId",
                ["id"] = "externalId",
                ["contenttype"] = "contentType",
                ["type"] = "contentType",
                ["title"] = "title",
                ["body"] = "body",
                ["content"] = "body",
                ["slug"] = "slug",
                ["sourceuri"] = "sourceUri",
                ["sourceurl"] = "sourceUri",
                ["uri"] = "sourceUri",
                ["url"] = "sourceUri"
            };

        private static readonly IReadOnlyDictionary<string, string> RequiredColumns =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["externalId"] = "externalId",
                ["contentType"] = "contentType",
                ["title"] = "title",
                ["body"] = "body"
            };

        private static readonly IReadOnlySet<string> KnownColumns =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "externalId",
                "contentType",
                "title",
                "body",
                "slug",
                "sourceUri"
            };

        private readonly IReadOnlyDictionary<string, int> _columns;
        private readonly IReadOnlyDictionary<int, string> _metadataColumns;

        private TabularContentHeader(
            IReadOnlyDictionary<string, int> columns,
            IReadOnlyDictionary<int, string> metadataColumns)
        {
            _columns = columns;
            _metadataColumns = metadataColumns;
        }

        public static TabularContentHeader From(IReadOnlyList<string> headerRow)
        {
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var metadataColumns = new Dictionary<int, string>();

            for (var index = 0; index < headerRow.Count; index++)
            {
                string header = RemoveByteOrderMark(headerRow[index]).Trim();

                if (string.IsNullOrWhiteSpace(header))
                {
                    continue;
                }

                string metadataKey = ReadMetadataKey(header);
                string canonicalName = ReadCanonicalName(header);

                if (!columns.ContainsKey(canonicalName) && KnownColumns.Contains(canonicalName))
                {
                    columns[canonicalName] = index;
                    continue;
                }

                metadataColumns[index] = metadataKey;
            }

            string[] missingColumns = RequiredColumns.Keys
                .Where(column => !columns.ContainsKey(column))
                .ToArray();

            if (missingColumns.Length > 0)
            {
                throw new FormatException(
                    $"Tabular exports must include columns: {string.Join(", ", RequiredColumns.Values)}. Missing: {string.Join(", ", missingColumns)}.");
            }

            return new TabularContentHeader(columns, metadataColumns);
        }

        public ExternalContentItem ToExternalContentItem(
            IReadOnlyList<string> row,
            int rowNumber)
        {
            return new ExternalContentItem
            {
                ExternalId = ReadRequiredValue(row, "externalId"),
                ContentType = ReadRequiredValue(row, "contentType"),
                Title = ReadRequiredValue(row, "title"),
                Body = ReadRequiredValue(row, "body"),
                Slug = ReadOptionalValue(row, "slug"),
                SourceUri = ReadOptionalUri(row, "sourceUri", rowNumber),
                Metadata = ReadMetadata(row)
            };
        }

        private string ReadRequiredValue(IReadOnlyList<string> row, string key)
        {
            return ReadValue(row, _columns[key]).Trim();
        }

        private string? ReadOptionalValue(IReadOnlyList<string> row, string key)
        {
            return _columns.TryGetValue(key, out int index)
                ? EmptyToNull(ReadValue(row, index).Trim())
                : null;
        }

        private Uri? ReadOptionalUri(
            IReadOnlyList<string> row,
            string key,
            int rowNumber)
        {
            string? value = ReadOptionalValue(row, key);

            if (value is null)
            {
                return null;
            }

            if (Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
            {
                return uri;
            }

            throw new FormatException($"Row {rowNumber} has an invalid sourceUri value.");
        }

        private Dictionary<string, string> ReadMetadata(IReadOnlyList<string> row)
        {
            var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach ((int index, string key) in _metadataColumns)
            {
                string value = ReadValue(row, index).Trim();

                if (!string.IsNullOrWhiteSpace(value))
                {
                    metadata[key] = value;
                }
            }

            return metadata;
        }

        private static string ReadValue(IReadOnlyList<string> row, int index)
        {
            return index < row.Count
                ? row[index] ?? string.Empty
                : string.Empty;
        }

        private static string ReadCanonicalName(string header)
        {
            string normalizedHeader = NormalizeHeader(header);

            return ColumnAliases.TryGetValue(normalizedHeader, out string? canonicalName)
                ? canonicalName
                : normalizedHeader;
        }

        private static string ReadMetadataKey(string header)
        {
            string trimmedHeader = RemoveByteOrderMark(header).Trim();

            if (trimmedHeader.StartsWith("metadata.", StringComparison.OrdinalIgnoreCase))
            {
                return trimmedHeader["metadata.".Length..].Trim();
            }

            if (trimmedHeader.StartsWith("meta.", StringComparison.OrdinalIgnoreCase))
            {
                return trimmedHeader["meta.".Length..].Trim();
            }

            return string.IsNullOrWhiteSpace(trimmedHeader)
                ? "unknown"
                : trimmedHeader;
        }

        private static string NormalizeHeader(string header)
        {
            string withoutByteOrderMark = RemoveByteOrderMark(header);
            var normalized = new StringBuilder(withoutByteOrderMark.Length);

            foreach (char character in withoutByteOrderMark)
            {
                if (char.IsLetterOrDigit(character))
                {
                    normalized.Append(char.ToLowerInvariant(character));
                }
            }

            return normalized.ToString();
        }

        private static string RemoveByteOrderMark(string? value)
        {
            return (value ?? string.Empty).TrimStart('\uFEFF');
        }

        private static string? EmptyToNull(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : value;
        }
    }
}
