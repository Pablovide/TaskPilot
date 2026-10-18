using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

public class PasswordHashTests
{
    [Fact]
    public void CreateKeepsValueUntouched()
    {
        var result = PasswordHash.Create(" $argon2id$abc ");

        Assert.True(result.IsSuccess);
        Assert.Equal(" $argon2id$abc ", result.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateEmptyFails(string? input)
    {
        var result = PasswordHash.Create(input);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.PasswordHashInvalid, result.Error);
    }

    [Fact]
    public void ToStringDoesNotLeakTheHash()
    {
        var hash = PasswordHash.Create("super-secret-hash").Value;

        Assert.DoesNotContain("super-secret-hash", hash.ToString(), StringComparison.Ordinal);
    }
}
