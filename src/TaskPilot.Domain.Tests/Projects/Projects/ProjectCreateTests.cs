using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectCreateTests
{
    private static readonly ProjectName Name = ProjectName.Create("TaskPilot").Value;
    private static readonly ProjectKey Key = ProjectKey.Create("TP").Value;

    [Fact]
    public void CreateInitialisesState()
    {
        var result = Project.Create(Name, Key, "  A board  ", false, Now);

        Assert.True(result.IsSuccess);
        var project = result.Value;
        Assert.NotEqual(default, project.Id);
        Assert.Equal(Name, project.Name);
        Assert.Equal(Key, project.Key);
        Assert.Equal("A board", project.Description);
        Assert.Equal(Now, project.CreatedAt);
        Assert.False(project.Archived);
        Assert.Equal(1, project.NextTaskNumber);
        Assert.Empty(project.Accesses);
        Assert.Null(project.RepositoryLink);
    }

    [Fact]
    public void CreateRaisesProjectCreated()
    {
        var project = Project.Create(Name, Key, null, false, Now).Value;

        var raised = Assert.IsType<ProjectCreated>(Assert.Single(project.DomainEvents));
        Assert.Equal(project.Id, raised.ProjectId);
        Assert.Equal(Now, raised.OccurredAt);
    }

    [Fact]
    public void CreateNullDescriptionBecomesEmpty()
    {
        Assert.Equal(string.Empty, Project.Create(Name, Key, null, false, Now).Value.Description);
    }

    [Fact]
    public void CreateWhenKeyTakenFails()
    {
        var result = Project.Create(Name, Key, "d", true, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.KeyTaken, result.Error);
    }

    [Fact]
    public void CreateWithDescriptionAtMaxLengthSucceeds()
    {
        var result = Project.Create(Name, Key, new string('d', Project.DescriptionMaxLength), false, Now);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void CreateWithTooLongDescriptionFails()
    {
        var result = Project.Create(Name, Key, new string('d', Project.DescriptionMaxLength + 1), false, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.DescriptionTooLong, result.Error);
    }

    [Fact]
    public void CreateRejectsNullName()
    {
        Assert.Throws<ArgumentNullException>(() => Project.Create(null!, Key, "d", false, Now));
    }

    [Fact]
    public void CreateRejectsNullKey()
    {
        Assert.Throws<ArgumentNullException>(() => Project.Create(Name, null!, "d", false, Now));
    }

    [Fact]
    public void ProjectsWithDifferentIdsAreNotEqual()
    {
        Assert.NotEqual(NewProject(), NewProject());
    }
}
