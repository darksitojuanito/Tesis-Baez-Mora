using Auth.Domain;

namespace Auth.Application.Ports;

public interface IUserStore
{
    Task<UserAccount?> FindAsync(string username, CancellationToken cancellationToken);
}
