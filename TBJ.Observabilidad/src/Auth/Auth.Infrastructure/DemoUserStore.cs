using Auth.Application.Ports;
using Auth.Domain;
using Microsoft.Extensions.Configuration;

namespace Auth.Infrastructure;

public sealed class DemoUserStore(IConfiguration configuration) : IUserStore
{
    public Task<UserAccount?> FindAsync(string username, CancellationToken cancellationToken)
    {
        var configuredUsername = configuration["DemoUser:Username"] ?? "Superadmin";
        var configuredPassword = configuration["DemoUser:Password"] ?? "Passw0rd";
        var user = string.Equals(username, configuredUsername, StringComparison.OrdinalIgnoreCase)
            ? new UserAccount { Username = configuredUsername, Password = configuredPassword, Role = "Operator" }
            : null;
        return Task.FromResult(user);
    }
}
