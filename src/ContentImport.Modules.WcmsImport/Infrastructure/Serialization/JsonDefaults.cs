using System.Text.Json;

namespace ContentImport.Modules.WcmsImport.Infrastructure.Serialization;

internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };
}
