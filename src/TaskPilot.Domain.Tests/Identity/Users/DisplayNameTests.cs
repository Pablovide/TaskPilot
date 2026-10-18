using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

public class DisplayNameTests
{
    [Fact]
    public void CreateValidInputTrims()
    {
        var result = DisplayName.Create("  Ada Lovelace ");

        Assert.True(result.IsSuccess);
        Assert.Equal("Ada Lovelace", result.Value.Value);
    }

    [Fact]
    public void CreateMaxLengthSucceeds()
    {
        Assert.True(DisplayName.Create(new string('a', DisplayName.MaxLength)).IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("bad\nname")]
    public void CreateInvalidInputFails(string? input)
    {
        var result = DisplayName.Create(input);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.DisplayNameInvalid, result.Error);
    }

    [Fact]
    public void CreateTooLongFails()
    {
        var result = DisplayName.Create(new string('a', DisplayName.MaxLength + 1));

        Assert.Equal(IdentityErrors.DisplayNameInvalid, result.Error);
    }
}
