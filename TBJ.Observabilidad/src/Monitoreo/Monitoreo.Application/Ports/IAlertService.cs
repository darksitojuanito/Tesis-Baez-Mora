using Monitoreo.Application.Dtos;

namespace Monitoreo.Application.Ports;

public interface IAlertService
{
    Task<IReadOnlyList<AlertDto>> ListAsync(int limit, CancellationToken cancellationToken);
    Task<bool> AcknowledgeAsync(Guid alertId, string username, CancellationToken cancellationToken);
}
