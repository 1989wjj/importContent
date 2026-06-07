using ContentImport.Modules.WcmsImport.Abstractions;

namespace ContentImport.Modules.WcmsImport.Common.Time;

internal sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
