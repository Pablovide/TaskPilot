using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemMemoryTests
{
    [Theory]
    [InlineData(CheckpointKind.Decision)]
    [InlineData(CheckpointKind.Progress)]
    [InlineData(CheckpointKind.Blocker)]
    public void AddCheckpointAppendsEntry(CheckpointKind kind)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddCheckpoint(kind, "  Chose option B  ", TaskTestData.Agent, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        var checkpoint = Assert.Single(task.Checkpoints);
        Assert.Equal(kind, checkpoint.Kind);
        Assert.Equal("Chose option B", checkpoint.Note);
        Assert.Equal(TaskTestData.Agent, checkpoint.Author);
        Assert.Equal(TaskTestData.Later, checkpoint.At);
    }

    [Fact]
    public void CheckpointsKeepInsertionOrder()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.AddCheckpoint(CheckpointKind.Progress, "one", TaskTestData.Agent, TaskTestData.Now));
        TaskTestData.AssertSuccess(task.AddCheckpoint(CheckpointKind.Decision, "two", TaskTestData.Agent, TaskTestData.Now));

        Assert.Equal(["one", "two"], task.Checkpoints.Select(c => c.Note));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void AddCheckpointWithoutNoteFails(string? note)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddCheckpoint(CheckpointKind.Progress, note, TaskTestData.Agent, TaskTestData.Now);

        Assert.Equal(TaskErrors.CheckpointNoteRequired, result.Error);
        Assert.Empty(task.Checkpoints);
    }

    [Fact]
    public void AddCheckpointWithUnknownKindThrows()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => task.AddCheckpoint((CheckpointKind)42, "note", TaskTestData.Agent, TaskTestData.Now));
    }

    [Theory]
    [InlineData(SummaryOutcome.Completed)]
    [InlineData(SummaryOutcome.Partial)]
    [InlineData(SummaryOutcome.Failed)]
    public void AddSummaryAppendsEntry(SummaryOutcome outcome)
    {
        var task = TaskTestData.NewTask();
        var author = TaskTestData.Human();

        var result = task.AddSummary(author, "  Did the work  ", outcome, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        var summary = Assert.Single(task.Summaries);
        Assert.Equal(author, summary.Author);
        Assert.Equal("Did the work", summary.Body);
        Assert.Equal(outcome, summary.Outcome);
        Assert.Equal(TaskTestData.Later, summary.At);
    }

    [Fact]
    public void EachRunAddsItsOwnSummary()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.AddSummary(TaskTestData.Agent, "run 1", SummaryOutcome.Partial, TaskTestData.Now));
        TaskTestData.AssertSuccess(task.AddSummary(TaskTestData.Agent, "run 2", SummaryOutcome.Completed, TaskTestData.Later));

        Assert.Equal(2, task.Summaries.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AddSummaryWithoutBodyFails(string? body)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddSummary(TaskTestData.Agent, body, SummaryOutcome.Completed, TaskTestData.Now);

        Assert.Equal(TaskErrors.SummaryBodyRequired, result.Error);
        Assert.Empty(task.Summaries);
    }

    [Fact]
    public void AddSummaryWithUnknownOutcomeThrows()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => task.AddSummary(TaskTestData.Agent, "body", (SummaryOutcome)42, TaskTestData.Now));
    }

    [Fact]
    public void MemoryCollectionsAreReadOnlyViews()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<NotSupportedException>(() => ((ICollection<Checkpoint>)task.Checkpoints).Clear());
        Assert.Throws<NotSupportedException>(() => ((ICollection<TaskSummary>)task.Summaries).Clear());
        Assert.Throws<NotSupportedException>(() => ((ICollection<Comment>)task.Comments).Clear());
        Assert.Throws<NotSupportedException>(() => ((ICollection<TaskLink>)task.Links).Clear());
    }
}
