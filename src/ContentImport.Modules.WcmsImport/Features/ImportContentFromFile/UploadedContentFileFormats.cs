namespace ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;

public static class UploadedContentFileFormats
{
    public const string JsonExtension = ".json";
    public const string CsvExtension = ".csv";
    public const string ExcelWorkbookExtension = ".xlsx";

    public static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            JsonExtension,
            CsvExtension,
            ExcelWorkbookExtension
        };

    public const string SupportedFileDescription = ".json, .csv, or .xlsx";
}
