using Generador.Application.Dtos;
using Generador.Application.Ports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Generador.Api.Controllers;

[ApiController]
[Route("api/simulations")]
[Authorize]
public sealed class SimulationsController(ISimulationService simulations) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<SimulationResponseDto>> Run([FromBody] SimulationRequestDto request,
        [FromHeader(Name = "X-Event-Count")] int? count,
        [FromHeader(Name = "X-Concurrency")] int? concurrency,
        [FromHeader(Name = "X-Interval-Ms")] int? interval,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await simulations.RunAsync(request, count, concurrency, interval, Request.Headers.Authorization.FirstOrDefault(), cancellationToken);
            return Accepted(result);
        }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }
}
