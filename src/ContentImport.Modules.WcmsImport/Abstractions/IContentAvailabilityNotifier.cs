using ContentImport.Modules.WcmsImport.Features.ImportContent;

namespace ContentImport.Modules.WcmsImport.Abstractions;

public interface IContentAvailabilityNotifier
{
    Task NotifyContentAvailableAsync(ContentImportCompletedEvent notification, CancellationToken cancellationToken);
}
