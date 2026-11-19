using TaskPilot.Domain.Projects.Access;

namespace TaskPilot.Domain.Tests.Projects.Access;

public class ProjectAccessCoverageTests
{
    [Fact]
    public void CoversTheOperationsImplementedByTasks31And32()
    {
        string[] expected =
        [
            "CreateTask", "UpdateTask", "MoveTask", "PromoteTask", "BlockTask", "UnblockTask", "AssignTask", "AddComment", "EditComment",
            "GetBoard", "GetTask", "ListComments", "ListTaskActivity",
            "GetProject", "ListProjectAccess", "ListProjectMembers",
        ];

        Assert.Equal(expected.Order(), ProjectAccessCoverage.Operations.Keys.Order());
    }

    [Fact]
    public void EveryWriteGoesThroughTheGuardAndEveryReadThroughTheVisibilityFilter()
    {
        string[] reads = ["GetBoard", "GetTask", "ListComments", "ListTaskActivity"];

        foreach (var (operationId, enforcement) in ProjectAccessCoverage.Operations)
        {
            Assert.Equal(
                reads.Contains(operationId) ? AccessEnforcement.VisibilityFilter : AccessEnforcement.Guard, enforcement);
        }
    }
}
