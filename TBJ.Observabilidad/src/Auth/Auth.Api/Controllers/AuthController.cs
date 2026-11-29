using Auth.Application.Dtos;
using Auth.Application.Ports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Auth.Api.Controllers;

[ApiController]
[Route("api/auth")]

//controlador basico para poder generar el token de bearer y poder usar las apis
public sealed class AuthController(IAuthService authService, ILogger<AuthController> logger) : ControllerBase
{
    [HttpPost("token")]
    [AllowAnonymous]
    public async Task<ActionResult<TokenResponse>> Token(LoginRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("Solicitud de token recibida para {Username}.", request.Username);
        var token = await authService.AuthenticateAsync(request, cancellationToken);
        if (token is null)
        {
            logger.LogWarning("Autenticación rechazada para {Username}.", request.Username);
            return Unauthorized(new { error = "Credenciales invalidas." });
        }

        logger.LogInformation("Bearer JWT emitido para {Username}; expiración UTC {ExpiresAtUtc}. El valor del token no se registra.", request.Username, token.ExpiresAtUtc);
        return Ok(token);
    }
}
