using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Users;

// Opaque: the domain never hashes or verifies passwords.
public sealed record PasswordHash
{
    private PasswordHash(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<PasswordHash> Create(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Result.Failure<PasswordHash>(IdentityErrors.PasswordHashInvalid)
            : Result.Success(new PasswordHash(value));

    // Keeps the hash out of logs and debugger output.
    public override string ToString() => "PasswordHash { Value = ***** }";
}
