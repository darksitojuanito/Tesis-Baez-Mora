using Auth.Application.Dtos;
using Auth.Application.Ports;

namespace Auth.Application;

public sealed class AuthService(IUserStore users, ITokenIssuer tokens) : IAuthService
{
    public async Task<TokenResponse?> AuthenticateAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
            return null;

        var user = await users.FindAsync(request.Username, cancellationToken);
        return user is { Enabled: true } && user.Password == request.Password ? tokens.Issue(user) : null;
    }
}
