using TaskPilot.Domain.Projects.Access;

namespace TaskPilot.Domain.Tests.Projects.Access;

public class ProjectAccessCoverageTests
{
    [Fact]
    public void CoversTheOperationsImplementedByTasks31To34()
    {
        string[] expected =
        [
            "CreateTask", "UpdateTask", "MoveTask", "PromoteTask", "BlockTask", "UnblockTask", "AssignTask", "AddComment", "EditComment",
            "GetBoard", "GetTask", "ListComments", "ListTaskActivity",
            "UploadAttachment", "ListAttachments", "DownloadAttachment", "RemoveAttachment", "AddLink", "RemoveLink",
            "GetProject", "ListProjectAccess", "ListProjectMembers",
            "GetProjectRepository", "LinkProjectRepository", "UpdateProjectRepository", "UnlinkProjectRepository",
            "SyncProjectRepository", "ListProjectRepositoryBranches",
            "QueueAnalystRun", "ListTaskAgentRuns", "GetAgentRun", "CancelAgentRun", "RetryAgentRun", "RetryAgentRunDelivery", "ListRefinementRounds",
            "GetRefinementRound", "AnswerRefinementQuestion", "ConfirmRefinementScore",
            "GetAgentRunProposal", "DownloadAgentRunProposalPatch", "ListTaskSummaries", "AddTaskSummary",
        ];

        Assert.Equal(expected.Order(), ProjectAccessCoverage.Operations.Keys.Order());
    }

    [Fact]
    public void EveryWriteGoesThroughTheGuardAndEveryReadThroughTheVisibilityFilter()
    {
        string[] reads = ["GetBoard", "GetTask", "ListComments", "ListTaskActivity", "ListAttachments"];

        foreach (var (operationId, enforcement) in ProjectAccessCoverage.Operations)
        {
            Assert.Equal(
                reads.Contains(operationId) ? AccessEnforcement.VisibilityFilter : AccessEnforcement.Guard, enforcement);
        }
    }
}
