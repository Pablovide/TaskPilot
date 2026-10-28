using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Projects;

public sealed record ProjectKey
{
    public const int MinLength = 2;
    public const int MaxLength = 10;

    private ProjectKey(string value)
    {
        Value = value;
    }

    public string Value { get; }

    // DECISION: lowercase input is rejected, not normalised to uppercase (spec says "uppercase letters").
    public static Result<ProjectKey> Create(string? value) =>
        value is { Length: >= MinLength and <= MaxLength } && value.All(char.IsAsciiLetterUpper)
            ? Result.Success(new ProjectKey(value))
            : Result.Failure<ProjectKey>(ProjectErrors.KeyInvalid);

    public override string ToString() => Value;
}
