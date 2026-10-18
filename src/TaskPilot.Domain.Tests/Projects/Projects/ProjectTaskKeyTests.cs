using TaskPilot.Domain.Projects.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectTaskKeyTests
{
    [Fact]
    public void ProjectKeyAndReservedNumberComposeIntoTheDisplayKey()
    {
        var project = Project.Create(
            ProjectName.Create("TaskPilot").Value, ProjectKey.Create("TP").Value, null, keyTaken: false, Now).Value;
        for (var i = 1; i < 42; i++)
        {
            Assert.True(project.ReserveTaskNumber().IsSuccess);
        }

        var number = project.ReserveTaskNumber().Value;

        Assert.Equal("TP-42", $"{project.Key}-{number}");
    }
}
