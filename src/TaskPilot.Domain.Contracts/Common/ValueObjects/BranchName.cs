using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

public sealed record BranchName
{
    public const int MaxLength = 255;

    private const string ForbiddenCharacters = "~^:?*[\\";

    private BranchName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<BranchName> Create(string? value) =>
        IsValid(value)
            ? Result.Success(new BranchName(value))
            : Result.Failure<BranchName>(CommonErrors.BranchNameInvalid);

    public override string ToString() => Value;

    // Subset of the git check-ref-format branch rules.
    private static bool IsValid([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength || value == "@")
        {
            return false;
        }

        if (value.StartsWith('/') || value.EndsWith('/') || value.StartsWith('-')
            || value.EndsWith('.') || value.EndsWith(".lock", StringComparison.Ordinal))
        {
            return false;
        }

        if (value.Contains("..", StringComparison.Ordinal) || value.Contains("//", StringComparison.Ordinal)
            || value.Contains("@{", StringComparison.Ordinal))
        {
            return false;
        }

        if (value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || ForbiddenCharacters.Contains(c)))
        {
            return false;
        }

        return value.Split('/').All(part => !part.StartsWith('.')
            && !part.EndsWith(".lock", StringComparison.Ordinal));
    }
}
