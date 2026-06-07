namespace ContentImport.Modules.WcmsImport.Features.ImportContent;

public sealed record ImportFailure(
    string ExternalId,
    string Reason);
