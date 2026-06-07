using ContentImport.Modules.WcmsImport.Features.ImportContent;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class ContentImportRequestTests
{
    [Test]
    public void Constructor_trims_source_system_and_stores_limits()
    {
        var request = new ContentImportRequest(" legacy-wcms ", 8, 10);

        Assert.Multiple(() =>
        {
            Assert.That(request.SourceSystem, Is.EqualTo("legacy-wcms"));
            Assert.That(request.MaxDegreeOfParallelism, Is.EqualTo(8));
            Assert.That(request.FailureReportLimit, Is.EqualTo(10));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_rejects_blank_source_system(string sourceSystem)
    {
        Assert.Throws<ArgumentException>(() => new ContentImportRequest(sourceSystem));
    }

    [TestCase(0)]
    [TestCase(65)]
    public void Constructor_rejects_parallelism_outside_safe_range(int maxDegreeOfParallelism)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ContentImportRequest("legacy-wcms", maxDegreeOfParallelism));
    }

    [TestCase(-1)]
    [TestCase(1001)]
    public void Constructor_rejects_failure_report_limit_outside_safe_range(int failureReportLimit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ContentImportRequest("legacy-wcms", failureReportLimit: failureReportLimit));
    }
}
