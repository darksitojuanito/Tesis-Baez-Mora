using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Monitoreo.Application.Dtos;
using Monitoreo.Application.Ports;

namespace Monitoreo.Api.Controllers;

[ApiController]
[Route("api/alerts")]
[Authorize]
public sealed class AlertsController(IAlertService alerts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AlertDto>>> List([FromQuery] int limit = 100, CancellationToken cancellationToken = default) =>
        Ok(await alerts.ListAsync(limit, cancellationToken));

    [HttpPost("{id:guid}/acknowledge")]
    public async Task<IActionResult> Acknowledge(Guid id, CancellationToken cancellationToken)
    {
        var username = User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("sub") ?? "operator";
        return await alerts.AcknowledgeAsync(id, username, cancellationToken) ? NoContent() : NotFound();
    }
}
