using Auth.Application.Dtos;

namespace Auth.Application.Ports;

public interface IAuthService
{
    Task<TokenResponse?> AuthenticateAsync(LoginRequest request, CancellationToken cancellationToken);
}
