using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Teams;

public sealed record TeamName
{
    public const int MaxLength = 100;

    private TeamName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<TeamName> Create(string? value)
    {
        var trimmed = value?.Trim();

        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength || trimmed.Any(char.IsControl)
            ? Result.Failure<TeamName>(IdentityErrors.TeamNameInvalid)
            : Result.Success(new TeamName(trimmed));
    }

    public override string ToString() => Value;
}
