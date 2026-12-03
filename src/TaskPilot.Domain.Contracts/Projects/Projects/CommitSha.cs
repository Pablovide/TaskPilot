using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Projects;

/// <summary>The full 40-character hexadecimal id of a git commit, kept in lowercase.</summary>
public sealed record CommitSha
{
    public const int Length = 40;

    private CommitSha(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<CommitSha> Create(string? value) =>
        value is { Length: Length } && value.All(char.IsAsciiHexDigit)
            ? Result.Success(new CommitSha(value.ToLowerInvariant()))
            : Result.Failure<CommitSha>(ProjectErrors.CommitShaInvalid);

    public override string ToString() => Value;
}
