using MediatR;

namespace ContentImport.Modules.WcmsImport.Features.GetImportedContent;

public sealed record GetImportedContentQuery : IRequest<IReadOnlyCollection<ImportedContentItem>>;
