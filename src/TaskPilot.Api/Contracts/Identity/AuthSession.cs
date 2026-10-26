namespace TaskPilot.Api.Contracts.Identity;

public sealed record AuthSession
{
    public required string AccessToken { get; init; }

    public required string TokenType { get; init; }

    public required int ExpiresIn { get; init; }

    public required MeDto User { get; init; }
}
