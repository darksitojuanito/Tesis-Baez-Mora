using Monitoreo.Application.Dtos;
using Monitoreo.Application.Ports;

namespace Monitoreo.Application;

public sealed class AlertService(IAlertRepository repository) : IAlertService
{
    public Task<IReadOnlyList<AlertDto>> ListAsync(int limit, CancellationToken cancellationToken) =>
        repository.ListAsync(Math.Clamp(limit, 1, 500), cancellationToken);

    public Task<bool> AcknowledgeAsync(Guid alertId, string username, CancellationToken cancellationToken) =>
        repository.AcknowledgeAsync(alertId, string.IsNullOrWhiteSpace(username) ? "operator" : username, cancellationToken);
}
