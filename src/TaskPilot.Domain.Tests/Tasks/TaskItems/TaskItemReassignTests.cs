using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemReassignTests
{
    [Fact]
    public void HumanToAgentRecordsReassignmentAndEvent()
    {
        var task = TaskTestData.AssignedToHuman(out var human);
        var by = TaskTestData.Human();
        var branch = TaskTestData.Branch();

        var result = task.Reassign(TaskTestData.Agent, by, "  Context  ", "  Implement it  ", branch, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskTestData.Agent, task.Assignee);
        Assert.Equal(branch, task.WorkingBranch);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        var record = Assert.Single(task.Reassignments);
        Assert.Equal(human, record.From);
        Assert.Equal(TaskTestData.Agent, record.To);
        Assert.Equal("Context", record.ContextNote);
        Assert.Equal("Implement it", record.Instruction);
        Assert.Equal(branch, record.Branch);
        Assert.Equal(by, record.By);
        Assert.Equal(TaskTestData.Later, record.At);
        var raised = Assert.IsType<TaskReassigned>(Assert.Single(task.DomainEvents));
        Assert.Equal(human, raised.From);
        Assert.Equal(TaskTestData.Agent, raised.To);
        Assert.Equal(by, raised.By);
    }

    [Fact]
    public void AgentToHumanNeedsNoInstruction()
    {
        var task = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(task.Assign(TaskTestData.Agent, TaskTestData.Agent, TaskTestData.Now));
        var human = TaskTestData.Human();

        var result = task.Reassign(human, human, "Please take over", null, TaskTestData.Branch(), TaskTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(human, task.Assignee);
        Assert.Null(Assert.Single(task.Reassignments).Instruction);
    }

    [Fact]
    public void HumanToHumanNeedsNoInstruction()
    {
        var task = TaskTestData.AssignedToHuman(out _);
        var other = TaskTestData.Human();

        var result = task.Reassign(other, other, "Handover", null, TaskTestData.Branch(), TaskTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(other, task.Assignee);
    }

    [Fact]
    public void ReassignKeepsExistingWorkingBranchWhenNoneProvided()
    {
        var task = TaskTestData.AssignedToHuman(out var first);
        var human = TaskTestData.Human();
        var branch = TaskTestData.Branch("feature/original");
        TaskTestData.AssertSuccess(task.Reassign(human, first, "First handover", null, branch, TaskTestData.Now));

        var result = task.Reassign(TaskTestData.Agent, human, "Second handover", "Do the thing", null, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(branch, task.WorkingBranch);
        Assert.Equal(2, task.Reassignments.Count);
        Assert.Equal(branch, task.Reassignments[1].Branch);
    }

    [Fact]
    public void ReassignWithNewBranchReplacesWorkingBranch()
    {
        var task = TaskTestData.AssignedToHuman(out var first);
        var human = TaskTestData.Human();
        TaskTestData.AssertSuccess(
            task.Reassign(human, first, "Handover", null, TaskTestData.Branch("feature/a"), TaskTestData.Now));
        var newBranch = TaskTestData.Branch("feature/b");

        TaskTestData.AssertSuccess(task.Reassign(TaskTestData.Agent, human, "Again", "Go", newBranch, TaskTestData.Now));

        Assert.Equal(newBranch, task.WorkingBranch);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ReassignWithoutContextNoteSucceedsStoresNullNote(string? note)
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Reassign(TaskTestData.Human(), first, note, "Instruction", TaskTestData.Branch(), TaskTestData.Now);

        TaskTestData.AssertSuccess(result);
        Assert.Null(Assert.Single(task.Reassignments).ContextNote);
    }

    [Fact]
    public void ReassignWithContextNoteStoresTrimmedNote()
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        TaskTestData.AssertSuccess(
            task.Reassign(TaskTestData.Human(), first, "  Handing over  ", null, TaskTestData.Branch(), TaskTestData.Now));

        Assert.Equal("Handing over", Assert.Single(task.Reassignments).ContextNote);
    }

    [Fact]
    public void ReassignHumanToAgentWithoutInstructionStillFailsInstructionRequired()
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Reassign(TaskTestData.Agent, first, null, " ", TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InstructionRequired, result.Error);
        AssertUnchanged(task, first);
    }

    [Fact]
    public void ReassignWithoutBranchStillFailsWorkingBranchRequired()
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Reassign(TaskTestData.Human(), first, null, null, null, TaskTestData.Now);

        Assert.Equal(TaskErrors.WorkingBranchRequired, result.Error);
        AssertUnchanged(task, first);
    }

    [Fact]
    public void ReassignWithoutAnyBranchFails()
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Reassign(TaskTestData.Human(), first, "Note", "Instruction", null, TaskTestData.Now);

        Assert.Equal(TaskErrors.WorkingBranchRequired, result.Error);
        AssertUnchanged(task, first);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void HumanToAgentWithoutInstructionFails(string? instruction)
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Reassign(TaskTestData.Agent, first, "Note", instruction, TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InstructionRequired, result.Error);
        AssertUnchanged(task, first);
    }

    [Fact]
    public void ReassignWithoutAssigneeFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.Reassign(TaskTestData.Human(), TaskTestData.Human(), "Note", null, TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.AssigneeRequired, result.Error);
        Assert.Null(task.Assignee);
    }

    [Fact]
    public void ReassignToCurrentAssigneeFails()
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Reassign(first, first, "Note", null, TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.SameAssignee, result.Error);
        AssertUnchanged(task, first);
    }

    [Fact]
    public void ReassignAgentToAgentFailsAsSameAssignee()
    {
        var task = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(task.Assign(TaskTestData.Agent, TaskTestData.Agent, TaskTestData.Now));

        var result = task.Reassign(TaskTestData.Agent, TaskTestData.Human(), "Note", "Instruction", TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.SameAssignee, result.Error);
    }

    [Fact]
    public void ReassignInDoneFails()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        var assignee = task.Assignee;

        var result = task.Reassign(TaskTestData.Agent, TaskTestData.Human(), "Note", "Instruction", TaskTestData.Branch(), TaskTestData.Now);

        Assert.Equal(TaskErrors.TaskClosed, result.Error);
        Assert.Equal(assignee, task.Assignee);
        Assert.Empty(task.Reassignments);
    }

    [Fact]
    public void ReassignDoesNotChangeStatus()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        var human = TaskTestData.Human();

        TaskTestData.AssertSuccess(
            task.Reassign(TaskTestData.Agent, human, "Note", "Instruction", TaskTestData.Branch(), TaskTestData.Now));

        Assert.Equal(TaskStatus.Doing, task.Status);
    }

    private static void AssertUnchanged(TaskItem task, Actor assignee)
    {
        Assert.Equal(assignee, task.Assignee);
        Assert.Empty(task.Reassignments);
        Assert.Null(task.WorkingBranch);
        Assert.Empty(task.DomainEvents);
    }
}
