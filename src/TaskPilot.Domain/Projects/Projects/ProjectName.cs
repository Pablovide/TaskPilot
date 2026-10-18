using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Projects;

public sealed record ProjectName
{
    public const int MaxLength = 100;

    private ProjectName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<ProjectName> Create(string? value)
    {
        var trimmed = value?.Trim();

        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength
            ? Result.Failure<ProjectName>(ProjectErrors.NameInvalid)
            : Result.Success(new ProjectName(trimmed));
    }

    public override string ToString() => Value;
}
