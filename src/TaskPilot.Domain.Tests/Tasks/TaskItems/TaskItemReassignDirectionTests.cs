using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemReassignDirectionTests
{
    private static TaskItem AssignedToAgent(out Actor agent)
    {
        var task = TaskTestData.NewTask();
        agent = TaskTestData.Agent;
        TaskTestData.AssertSuccess(task.Assign(agent, agent, TaskTestData.Now));
        task.ClearDomainEvents();

        return task;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AgentToHumanWithoutContextNoteFails(string? note)
    {
        var task = AssignedToAgent(out var agent);
        var human = TaskTestData.Human();

        var result = task.Reassign(human, human, note, null, TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.ContextNoteRequired, result.Error);
        Assert.Equal(agent, task.Assignee);
        Assert.Empty(task.Reassignments);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void AgentToHumanWithoutAnyBranchFails()
    {
        var task = AssignedToAgent(out var agent);
        var human = TaskTestData.Human();

        var result = task.Reassign(human, human, "Please take over", null, null, TaskTestData.Now);

        Assert.Equal(TaskErrors.WorkingBranchRequired, result.Error);
        Assert.Equal(agent, task.Assignee);
        Assert.Empty(task.Reassignments);
    }

    [Fact]
    public void AgentToHumanUsesTheBranchAlreadySetOnTheTask()
    {
        var task = TaskTestData.AssignedToHuman(out var first);
        var branch = TaskTestData.Branch("feature/kept");
        TaskTestData.AssertSuccess(task.Reassign(TaskTestData.Agent, first, "Go", "Implement", branch, TaskTestData.Now));
        var human = TaskTestData.Human();

        var result = task.Reassign(human, human, "Back to you", null, null, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(branch, task.WorkingBranch);
        Assert.Equal(branch, task.Reassignments[^1].Branch);
        Assert.Null(task.Reassignments[^1].Instruction);
    }

    [Fact]
    public void HumanToHumanWithoutAnyBranchFails()
    {
        var task = TaskTestData.AssignedToHuman(out var first);
        var other = TaskTestData.Human();

        var result = task.Reassign(other, first, "Handover", null, null, TaskTestData.Now);

        Assert.Equal(TaskErrors.WorkingBranchRequired, result.Error);
        Assert.Equal(first, task.Assignee);
    }

    [Fact]
    public void EveryReassignmentIsRecordedAsItsOwnChild()
    {
        var task = TaskTestData.AssignedToHuman(out var first);
        var human = TaskTestData.Human();
        TaskTestData.AssertSuccess(
            task.Reassign(TaskTestData.Agent, first, "To agent", "Do it", TaskTestData.Branch(), TaskTestData.Now));
        TaskTestData.AssertSuccess(task.Reassign(human, human, "To human", null, null, TaskTestData.Later));

        Assert.Equal(2, task.Reassignments.Count);
        Assert.Equal(2, task.DomainEvents.Count);
        Assert.Equal(TaskTestData.Agent, task.Reassignments[1].From);
        Assert.Equal(human, task.Reassignments[1].To);
    }
}
