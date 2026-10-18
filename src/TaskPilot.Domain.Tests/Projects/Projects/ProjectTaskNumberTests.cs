using TaskPilot.Domain.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectTaskNumberTests
{
    [Fact]
    public void ReserveReturnsSequentialNumbers()
    {
        var project = NewProject();

        var first = project.ReserveTaskNumber();
        var second = project.ReserveTaskNumber();

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(1, first.Value.Value);
        Assert.Equal(2, second.Value.Value);
        Assert.Equal(3, project.NextTaskNumber);
    }

    [Fact]
    public void ReserveOnArchivedProjectFailsAndKeepsCounter()
    {
        var project = NewProject();
        project.ReserveTaskNumber();
        project.Archive();

        var result = project.ReserveTaskNumber();

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.Archived, result.Error);
        Assert.Equal(2, project.NextTaskNumber);
    }

    [Fact]
    public void ReserveWorksAgainAfterUnarchive()
    {
        var project = NewProject();
        project.Archive();
        project.Unarchive();

        var result = project.ReserveTaskNumber();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Value);
    }
}
