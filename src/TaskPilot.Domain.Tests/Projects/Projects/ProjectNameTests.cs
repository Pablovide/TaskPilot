using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectNameTests
{
    [Fact]
    public void CreateTrimsValue()
    {
        var result = ProjectName.Create("  TaskPilot  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("TaskPilot", result.Value.Value);
        Assert.Equal("TaskPilot", result.Value.ToString());
    }

    [Fact]
    public void CreateAtMaxLengthSucceeds()
    {
        Assert.True(ProjectName.Create(new string('a', ProjectName.MaxLength)).IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateBlankFails(string? name)
    {
        var result = ProjectName.Create(name);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NameInvalid, result.Error);
    }

    [Fact]
    public void CreateTooLongFails()
    {
        var result = ProjectName.Create(new string('a', ProjectName.MaxLength + 1));

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NameInvalid, result.Error);
    }
}
