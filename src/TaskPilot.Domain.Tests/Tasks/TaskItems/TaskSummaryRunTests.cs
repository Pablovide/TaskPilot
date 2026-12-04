using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

/// <summary>3.7 WS0: run summaries in the task's memory (C14, C15).</summary>
public sealed class TaskSummaryRunTests
{
    [Fact]
    public void AddSummaryWithRunIdRaisesTaskSummaryAdded()
    {
        var task = TaskTestData.NewTask();
        task.ClearDomainEvents();
        var runId = AgentRunId.New();

        var result = task.AddSummary(TaskTestData.Agent, "Run summary", SummaryOutcome.Partial, TaskTestData.Later, runId);

        TaskTestData.AssertSuccess(result);
        Assert.Equal(runId, result.Value.RunId);
        var raised = Assert.IsType<TaskSummaryAdded>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, raised.TaskItemId);
        Assert.Equal(result.Value.Id, raised.SummaryId);
        Assert.Equal(SummaryOutcome.Partial, raised.Outcome);
        Assert.Equal(TaskTestData.Agent, raised.Author);
        Assert.Equal(runId, raised.RunId);
        Assert.Equal(TaskTestData.Later, raised.OccurredAt);
    }

    [Fact]
    public void AddSummaryByAHumanHasNoRunIdAndStillRaisesTheEvent()
    {
        var task = TaskTestData.NewTask();
        task.ClearDomainEvents();
        var human = TaskTestData.Human();

        var result = task.AddSummary(human, "Taking it back", SummaryOutcome.Completed, TaskTestData.Now);

        Assert.Null(result.Value.RunId);
        var raised = Assert.IsType<TaskSummaryAdded>(Assert.Single(task.DomainEvents));
        Assert.Null(raised.RunId);
        Assert.Equal(human, raised.Author);
    }

    [Fact]
    public void AddSummaryBodyOver4000Fails()
    {
        var task = TaskTestData.NewTask();
        task.ClearDomainEvents();

        var atCap = task.AddSummary(TaskTestData.Agent, new string('a', TaskSummary.BodyMaxLength), SummaryOutcome.Completed, TaskTestData.Now);
        var over = task.AddSummary(TaskTestData.Agent, new string('a', TaskSummary.BodyMaxLength + 1), SummaryOutcome.Completed, TaskTestData.Now);

        Assert.Equal(4000, TaskSummary.BodyMaxLength);
        TaskTestData.AssertSuccess(atCap);
        Assert.Equal(TaskErrors.SummaryBodyTooLong, over.Error);
        Assert.Single(task.Summaries);
        Assert.Single(task.DomainEvents);
    }

    [Fact]
    public void AddSummaryBodyIsTrimmedBeforeTheCap()
    {
        var task = TaskTestData.NewTask();

        var result = task.AddSummary(TaskTestData.Agent, "  " + new string('a', TaskSummary.BodyMaxLength) + "  ", SummaryOutcome.Failed, TaskTestData.Now);

        TaskTestData.AssertSuccess(result);
        Assert.Equal(TaskSummary.BodyMaxLength, result.Value.Body.Length);
    }
}
