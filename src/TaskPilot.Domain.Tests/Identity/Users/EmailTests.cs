using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

public class EmailTests
{
    [Theory]
    [InlineData("ada@example.com", "ada@example.com")]
    [InlineData("  Ada.Lovelace@Example.COM  ", "ada.lovelace@example.com")]
    [InlineData("a+tag@sub.example.org", "a+tag@sub.example.org")]
    public void CreateValidInputNormalizesToTrimmedLowercase(string input, string expected)
    {
        var result = Email.Create(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    [InlineData("@example.com")]
    [InlineData("ada@")]
    [InlineData("ada@@example.com")]
    [InlineData("a@b@example.com")]
    [InlineData("ada@example")]
    [InlineData("ada@.example.com")]
    [InlineData("ada@example.com.")]
    [InlineData("ada@exa..mple.com")]
    [InlineData("ada@-example.com")]
    [InlineData(".ada@example.com")]
    [InlineData("ada.@example.com")]
    [InlineData("a..da@example.com")]
    [InlineData("ad a@example.com")]
    [InlineData("ada@exam ple.com")]
    public void CreateInvalidInputFails(string? input)
    {
        var result = Email.Create(input);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.EmailInvalid, result.Error);
    }

    [Fact]
    public void CreateLocalPartTooLongFails()
    {
        var result = Email.Create(new string('a', 65) + "@example.com");

        Assert.Equal(IdentityErrors.EmailInvalid, result.Error);
    }

    [Fact]
    public void CreateTotalLengthTooLongFails()
    {
        var result = Email.Create("a@" + new string('b', Email.MaxLength) + ".com");

        Assert.Equal(IdentityErrors.EmailInvalid, result.Error);
    }

    [Fact]
    public void EmailsWithSameNormalizedValueAreEqual()
    {
        Assert.Equal(Email.Create("ADA@example.com").Value, Email.Create("ada@example.com").Value);
    }
}
