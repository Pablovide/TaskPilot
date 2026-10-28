using System.Diagnostics.CodeAnalysis;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Users;

public sealed record Email
{
    public const int MaxLength = 254;

    private const int MaxLocalLength = 64;

    private Email(string value)
    {
        Value = value;
    }

    public string Value { get; }

    // Normalizes to trimmed lowercase, then applies a pragmatic structural check (not full RFC 5322).
    public static Result<Email> Create(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant();

        return IsValid(normalized)
            ? Result.Success(new Email(normalized))
            : Result.Failure<Email>(IdentityErrors.EmailInvalid);
    }

    public override string ToString() => Value;

    private static bool IsValid([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength
            || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        var at = value.IndexOf('@', StringComparison.Ordinal);
        if (at < 1 || at != value.LastIndexOf('@'))
        {
            return false;
        }

        var local = value[..at];
        var domain = value[(at + 1)..];

        return local.Length <= MaxLocalLength
            && IsDotSafe(local)
            && domain.Contains('.')
            && IsDotSafe(domain)
            && !domain.StartsWith('-')
            && !domain.EndsWith('-');
    }

    private static bool IsDotSafe(string part) =>
        !part.StartsWith('.') && !part.EndsWith('.') && !part.Contains("..", StringComparison.Ordinal);
}
