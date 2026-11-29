namespace Auth.Domain;

public sealed class UserAccount
{
    public required string Username { get; init; }
    public required string Password { get; init; }
    public string Role { get; init; } = "Operator";
    public bool Enabled { get; init; } = true;
}
