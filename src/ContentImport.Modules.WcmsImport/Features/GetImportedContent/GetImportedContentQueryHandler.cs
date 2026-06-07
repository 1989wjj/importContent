using ContentImport.Modules.WcmsImport.Abstractions;
using MediatR;

namespace ContentImport.Modules.WcmsImport.Features.GetImportedContent;

public sealed class GetImportedContentQueryHandler
    : IRequestHandler<GetImportedContentQuery, IReadOnlyCollection<ImportedContentItem>>
{
    private readonly IImportedContentReader _contentReader;

    public GetImportedContentQueryHandler(IImportedContentReader contentReader)
    {
        _contentReader = contentReader;
    }

    public Task<IReadOnlyCollection<ImportedContentItem>> Handle(
        GetImportedContentQuery request,
        CancellationToken cancellationToken)
    {
        return _contentReader.ReadImportedContentAsync(cancellationToken);
    }
}
