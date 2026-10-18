using TaskPilot.Domain.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectArchiveTests
{
    [Fact]
    public void ArchiveMarksProjectArchived()
    {
        var project = NewProject();

        var result = project.Archive();

        Assert.True(result.IsSuccess);
        Assert.True(project.Archived);
    }

    [Fact]
    public void ArchiveTwiceFails()
    {
        var project = NewProject();
        project.Archive();

        var result = project.Archive();

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.Archived, result.Error);
    }

    [Fact]
    public void UnarchiveRestoresProject()
    {
        var project = NewProject();
        project.Archive();

        var result = project.Unarchive();

        Assert.True(result.IsSuccess);
        Assert.False(project.Archived);
    }

    [Fact]
    public void UnarchiveActiveProjectFails()
    {
        var result = NewProject().Unarchive();

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NotArchived, result.Error);
    }
}
