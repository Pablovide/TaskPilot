using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity;

internal static class IdentityTestData
{
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    public static Email ValidEmail(string value = "ada@example.com") => Email.Create(value).Value;

    public static DisplayName ValidDisplayName(string value = "Ada Lovelace") => DisplayName.Create(value).Value;

    public static PasswordHash ValidPasswordHash(string value = "hash-value") => PasswordHash.Create(value).Value;

    public static User InitialAdmin(string email = "admin@example.com") =>
        User.CreateInitialAdmin(ValidEmail(email), ValidDisplayName("Admin"), ValidPasswordHash(), emailTaken: false, Now).Value;

    public static User UserCreatedBy(User creator, Role role = Role.Member, string email = "user@example.com") =>
        User.Create(creator, ValidEmail(email), ValidDisplayName(), ValidPasswordHash(), role, emailTaken: false, Now).Value;
}
