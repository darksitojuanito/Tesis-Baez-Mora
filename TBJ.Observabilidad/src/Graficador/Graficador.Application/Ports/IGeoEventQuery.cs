using Graficador.Application.Dtos;

namespace Graficador.Application.Ports;

public interface IGeoEventQuery
{
    Task<IReadOnlyList<GeoEventDto>> ListAsync(int limit, CancellationToken cancellationToken);
}
