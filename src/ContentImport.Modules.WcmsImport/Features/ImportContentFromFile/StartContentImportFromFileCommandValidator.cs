using FluentValidation;

namespace ContentImport.Modules.WcmsImport.Features.ImportContentFromFile;

public sealed class StartContentImportFromFileCommandValidator
    : AbstractValidator<StartContentImportFromFileCommand>
{
    public const long MaxFileLengthBytes = 25L * 1024 * 1024;

    public StartContentImportFromFileCommandValidator()
    {
        RuleFor(command => command.SourceSystem)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(command => command.MaxDegreeOfParallelism)
            .InclusiveBetween(1, 64)
            .WithMessage("Use a value from 1 to 64 to keep import parallelism bounded.");

        RuleFor(command => command.FailureReportLimit)
            .InclusiveBetween(0, 1_000)
            .WithMessage("Use a value from 0 to 1000 to avoid retaining too many failures in memory.");

        RuleFor(command => command.FileName)
            .NotEmpty()
            .MaximumLength(260);

        RuleFor(command => command.FileName)
            .Must(fileName => UploadedContentFileFormats.SupportedExtensions.Contains(Path.GetExtension(fileName)))
            .When(command => !string.IsNullOrWhiteSpace(command.FileName))
            .WithMessage($"Upload a WCMS export file in one of these formats: {UploadedContentFileFormats.SupportedFileDescription}.");

        RuleFor(command => command.ContentType)
            .MaximumLength(100);

        RuleFor(command => command.FileLength)
            .GreaterThan(0)
            .LessThanOrEqualTo(MaxFileLengthBytes)
            .WithMessage("Upload a non-empty WCMS export file no larger than 25 MB.");

        RuleFor(command => command.Content)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(stream => stream.CanRead)
            .WithMessage("Uploaded file stream must be readable.");
    }
}
