using FluentValidation;

namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed class StartContentImportCommandValidator : AbstractValidator<StartContentImportCommand>
{
    public StartContentImportCommandValidator()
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
    }
}
