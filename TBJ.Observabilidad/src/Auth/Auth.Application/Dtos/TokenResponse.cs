namespace Auth.Application.Dtos;

public sealed record TokenResponse(string AccessToken, string TokenType, DateTime ExpiresAtUtc);
