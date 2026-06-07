using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;

public sealed class StartContentImportFromFileRequest
{
    public string? SourceSystem { get; init; }

    public int? MaxDegreeOfParallelism { get; init; }

    public int? FailureReportLimit { get; init; }

    [Required]
    public IFormFile File { get; init; } = default!;
}
