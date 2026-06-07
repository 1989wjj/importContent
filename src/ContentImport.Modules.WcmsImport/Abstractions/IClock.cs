namespace ContentImport.Modules.WcmsImport.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
