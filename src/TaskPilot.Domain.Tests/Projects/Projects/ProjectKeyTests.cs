using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectKeyTests
{
    [Theory]
    [InlineData("TP")]
    [InlineData("TASK")]
    [InlineData("ABCDEFGHIJ")]
    public void CreateValidKeySucceeds(string key)
    {
        var result = ProjectKey.Create(key);

        Assert.True(result.IsSuccess);
        Assert.Equal(key, result.Value.Value);
        Assert.Equal(key, result.Value.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("T")]
    [InlineData("ABCDEFGHIJK")]
    [InlineData("tp")]
    [InlineData("Tp")]
    [InlineData("T1")]
    [InlineData("T-P")]
    [InlineData(" TP")]
    [InlineData("ÑÑ")]
    public void CreateInvalidKeyFails(string? key)
    {
        var result = ProjectKey.Create(key);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.KeyInvalid, result.Error);
    }

    [Fact]
    public void KeysWithSameValueAreEqual()
    {
        Assert.Equal(ProjectKey.Create("TP").Value, ProjectKey.Create("TP").Value);
    }
}
