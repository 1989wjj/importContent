namespace ContentImport.Modules.WcmsImport.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public int BatchSize { get; init; } = 20;

    public int PollIntervalSeconds { get; init; } = 5;

    public int MaxAttempts { get; init; } = 10;
}
