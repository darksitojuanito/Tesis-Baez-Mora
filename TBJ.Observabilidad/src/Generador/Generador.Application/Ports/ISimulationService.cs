using Generador.Application.Dtos;

namespace Generador.Application.Ports;

public interface ISimulationService
{
    Task<SimulationResponseDto> RunAsync(SimulationRequestDto request, int? headerCount, int? headerConcurrency,
        int? headerInterval, string? authorization, CancellationToken cancellationToken);
}
