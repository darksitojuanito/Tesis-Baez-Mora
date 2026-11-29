using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Auth.Api.Controllers;

[ApiController]
[Route("api/auth")]

//validacion del token de bearer para poder usar las apis
public sealed class IdentityController : ControllerBase
{
    [HttpGet("validate")]
    [Authorize]
    public IActionResult Validate() => Ok(new
    {
        valid = User.Identity?.IsAuthenticated == true,
        subject = User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("sub"),
        role = User.FindFirstValue(ClaimTypes.Role)
    });
}
