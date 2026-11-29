using Auth.Application.Dtos;
using Auth.Domain;

namespace Auth.Application.Ports;

public interface ITokenIssuer
{
    TokenResponse Issue(UserAccount user);
}
