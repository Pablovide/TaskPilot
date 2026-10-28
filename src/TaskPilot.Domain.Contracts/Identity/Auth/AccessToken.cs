namespace TaskPilot.Domain.Identity.Auth;

public sealed record AccessToken(string Value, int ExpiresInSeconds);
