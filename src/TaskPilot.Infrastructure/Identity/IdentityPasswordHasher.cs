using Microsoft.AspNetCore.Identity;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Infrastructure.Identity;

/// <summary><see cref="IPasswordHasher"/> over ASP.NET Core Identity's <see cref="PasswordHasher{TUser}"/> (PBKDF2, versioned format).</summary>
internal sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    // The Identity hasher ignores the user instance; the format carries salt, iterations and PRF.
    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string passwordHash, string password) =>
        _hasher.VerifyHashedPassword(null!, passwordHash, password) is not PasswordVerificationResult.Failed;
}
