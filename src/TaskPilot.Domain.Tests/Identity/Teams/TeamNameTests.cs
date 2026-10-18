using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Teams;

namespace TaskPilot.Domain.Tests.Identity.Teams;

public class TeamNameTests
{
    [Fact]
    public void CreateValidInputTrims()
    {
        var result = TeamName.Create("  Platform ");

        Assert.True(result.IsSuccess);
        Assert.Equal("Platform", result.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("tab\tname")]
    public void CreateInvalidInputFails(string? input)
    {
        var result = TeamName.Create(input);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TeamNameInvalid, result.Error);
    }

    [Fact]
    public void CreateTooLongFails()
    {
        var result = TeamName.Create(new string('a', TeamName.MaxLength + 1));

        Assert.Equal(IdentityErrors.TeamNameInvalid, result.Error);
    }

    [Fact]
    public void CreateMaxLengthSucceeds()
    {
        Assert.True(TeamName.Create(new string('a', TeamName.MaxLength)).IsSuccess);
    }
}
