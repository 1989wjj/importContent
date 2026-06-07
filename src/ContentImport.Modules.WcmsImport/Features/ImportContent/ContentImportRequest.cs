namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record ContentImportRequest
{
    public ContentImportRequest(
        string sourceSystem,
        int maxDegreeOfParallelism = 4,
        int failureReportLimit = 25)
    {
        if (string.IsNullOrWhiteSpace(sourceSystem))
        {
            throw new ArgumentException("Source system is required.", nameof(sourceSystem));
        }

        if (maxDegreeOfParallelism is < 1 or > 64)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDegreeOfParallelism),
                "Use a value from 1 to 64 to keep parallelism bounded.");
        }

        if (failureReportLimit is < 0 or > 1_000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(failureReportLimit),
                "Use a value from 0 to 1000 to avoid storing every failure in memory.");
        }

        SourceSystem = sourceSystem.Trim();
        MaxDegreeOfParallelism = maxDegreeOfParallelism;
        FailureReportLimit = failureReportLimit;
    }

    public string SourceSystem { get; }

    public int MaxDegreeOfParallelism { get; }

    public int FailureReportLimit { get; }
}
