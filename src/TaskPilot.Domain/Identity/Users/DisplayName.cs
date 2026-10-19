using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Users;

public sealed record DisplayName
{
    public const int MaxLength = 100;

    private DisplayName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<DisplayName> Create(string? value)
    {
        var trimmed = value?.Trim();

        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength || trimmed.Any(char.IsControl)
            ? Result.Failure<DisplayName>(IdentityErrors.DisplayNameInvalid)
            : Result.Success(new DisplayName(trimmed));
    }

    public override string ToString() => Value;
}
