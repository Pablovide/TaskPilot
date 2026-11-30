using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class CommitShaTests
{
    [Fact]
    public void CreateAcceptsFortyHexadecimalCharactersAndLowercasesThem()
    {
        var result = CommitSha.Create("7FD1A60B01F91B314F59955A4E4D4E80D8EDF11D");

        Assert.True(result.IsSuccess);
        Assert.Equal("7fd1a60b01f91b314f59955a4e4d4e80d8edf11d", result.Value.Value);
        Assert.Equal(result.Value.Value, result.Value.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7fd1a60")]
    [InlineData("7fd1a60b01f91b314f59955a4e4d4e80d8edf11d0")]
    [InlineData("gfd1a60b01f91b314f59955a4e4d4e80d8edf11d")]
    public void CreateRejectsAnythingElse(string? value)
    {
        var result = CommitSha.Create(value);

        Assert.Equal(ProjectErrors.CommitShaInvalid, result.Error);
    }
}
