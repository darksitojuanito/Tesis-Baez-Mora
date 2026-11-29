using Graficador.Application.Dtos;
using Graficador.Application.Ports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Graficador.Api.Controllers;

[ApiController]
[Route("api/geo")]
[Authorize]
public sealed class GeoController(IGeoEventQuery events) : ControllerBase
{
    [HttpGet("events")]
    public async Task<ActionResult<IReadOnlyList<GeoEventDto>>> Events([FromQuery] int limit = 500, CancellationToken cancellationToken = default) =>
        Ok(await events.ListAsync(limit, cancellationToken));
}
