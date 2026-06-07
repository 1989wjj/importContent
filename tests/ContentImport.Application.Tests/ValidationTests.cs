using ContentImport.Modules.WcmsImport.Common.Behaviors;
using ContentImport.Modules.WcmsImport.Features.ImportContent;
using ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace ContentImport.Modules.WcmsImport.Tests;

[TestFixture]
public sealed class ValidationTests
{
    [Test]
    public async Task StartContentImportCommandValidator_accepts_valid_command()
    {
        var validator = new StartContentImportCommandValidator();

        var result = await validator.ValidateAsync(
            new StartContentImportCommand("legacy-wcms", 4, 25));

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public async Task StartContentImportCommandValidator_rejects_invalid_command()
    {
        var validator = new StartContentImportCommandValidator();

        var result = await validator.ValidateAsync(
            new StartContentImportCommand("", 0, -1));

        string[] invalidProperties = result.Errors
            .Select(error => error.PropertyName)
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportCommand.SourceSystem)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportCommand.MaxDegreeOfParallelism)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportCommand.FailureReportLimit)));
        });
    }

    [Test]
    public async Task StartContentImportFromFileCommandValidator_accepts_valid_json_upload()
    {
        var validator = new StartContentImportFromFileCommandValidator();
        using var stream = new MemoryStream([1, 2, 3]);

        var result = await validator.ValidateAsync(
            new StartContentImportFromFileCommand(
                "legacy-wcms",
                4,
                25,
                "content-export.json",
                "application/json",
                stream.Length,
                stream));

        Assert.That(result.IsValid, Is.True);
    }

    [TestCase("content-export.csv")]
    [TestCase("content-export.xlsx")]
    public async Task StartContentImportFromFileCommandValidator_accepts_supported_tabular_uploads(
        string fileName)
    {
        var validator = new StartContentImportFromFileCommandValidator();
        using var stream = new MemoryStream([1, 2, 3]);

        var result = await validator.ValidateAsync(
            new StartContentImportFromFileCommand(
                "legacy-wcms",
                4,
                25,
                fileName,
                "application/octet-stream",
                stream.Length,
                stream));

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public async Task StartContentImportFromFileCommandValidator_rejects_invalid_upload()
    {
        var validator = new StartContentImportFromFileCommandValidator();

        var result = await validator.ValidateAsync(
            new StartContentImportFromFileCommand(
                "",
                0,
                -1,
                "content-export.txt",
                new string('x', 101),
                0,
                Stream.Null));

        string[] invalidProperties = result.Errors
            .Select(error => error.PropertyName)
            .Distinct()
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportFromFileCommand.SourceSystem)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportFromFileCommand.MaxDegreeOfParallelism)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportFromFileCommand.FailureReportLimit)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportFromFileCommand.FileName)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportFromFileCommand.ContentType)));
            Assert.That(invalidProperties, Does.Contain(nameof(StartContentImportFromFileCommand.FileLength)));
        });
    }

    [Test]
    public void StartContentImportFromFileRequest_captures_multipart_form_values_for_swagger()
    {
        using var stream = new MemoryStream([1, 2, 3]);
        var file = new FormFile(stream, 0, stream.Length, "file", "content-export.csv");

        var request = new StartContentImportFromFileRequest
        {
            SourceSystem = "legacy-wcms-csv",
            MaxDegreeOfParallelism = 4,
            FailureReportLimit = 25,
            File = file
        };

        Assert.Multiple(() =>
        {
            Assert.That(request.SourceSystem, Is.EqualTo("legacy-wcms-csv"));
            Assert.That(request.MaxDegreeOfParallelism, Is.EqualTo(4));
            Assert.That(request.FailureReportLimit, Is.EqualTo(25));
            Assert.That(request.File.FileName, Is.EqualTo("content-export.csv"));
        });
    }

    [Test]
    public async Task ValidationBehavior_calls_next_handler_when_there_are_no_validators()
    {
        var behavior = new ValidationBehavior<SampleRequest, string>([]);
        bool nextWasCalled = false;

        string result = await behavior.Handle(
            new SampleRequest(""),
            () =>
            {
                nextWasCalled = true;
                return Task.FromResult("handled");
            },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(nextWasCalled, Is.True);
            Assert.That(result, Is.EqualTo("handled"));
        });
    }

    [Test]
    public async Task ValidationBehavior_calls_next_handler_when_validation_passes()
    {
        var validator = new InlineValidator<SampleRequest>();
        validator.RuleFor(request => request.Name).NotEmpty();
        var behavior = new ValidationBehavior<SampleRequest, string>([validator]);

        string result = await behavior.Handle(
            new SampleRequest("valid"),
            () => Task.FromResult("handled"),
            CancellationToken.None);

        Assert.That(result, Is.EqualTo("handled"));
    }

    [Test]
    public void ValidationBehavior_throws_validation_exception_and_skips_next_handler()
    {
        var validator = new InlineValidator<SampleRequest>();
        validator.RuleFor(request => request.Name).NotEmpty();
        var behavior = new ValidationBehavior<SampleRequest, string>([validator]);
        bool nextWasCalled = false;

        ValidationException? exception = Assert.ThrowsAsync<ValidationException>(async () =>
            await behavior.Handle(
                new SampleRequest(""),
                () =>
                {
                    nextWasCalled = true;
                    return Task.FromResult("handled");
                },
                CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(exception, Is.Not.Null);
            Assert.That(exception!.Errors.Single().PropertyName, Is.EqualTo(nameof(SampleRequest.Name)));
            Assert.That(nextWasCalled, Is.False);
        });
    }

    private sealed record SampleRequest(string Name) : IRequest<string>;
}
