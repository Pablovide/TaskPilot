using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Repositories.Agents;
using TaskPilot.Infrastructure.Persistence.Repositories.Tasks;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>
/// 3.6 review 1 R1-06: <c>UpdateAsync</c> of the task, round and run repositories refuses a detached aggregate (one read without
/// tracking carries no row version and would save <c>WHERE Version IS NULL</c>), and accepts a tracked one. No database: only
/// the change tracker is involved.
/// </summary>
public sealed class DetachedAggregateUpdateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static TaskPilotDbContext Context() => new(new DbContextOptionsBuilder<TaskPilotDbContext>()
        .UseSqlServer("Server=unused;Database=unused")
        .Options);

    private static TaskItem NewTask() =>
        TaskItem.Create(ProjectId.New(), TaskNumber.Create(1).Value, "Title", null, Actor.Agent(), 1m, Now).Value;

    [Fact]
    public async Task ADetachedTaskIsRefused()
    {
        using var context = Context();
        var repository = new TaskItemRepository(context);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateAsync(NewTask()));

        Assert.Contains("Detached aggregate", error.Message, StringComparison.Ordinal);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ADetachedRoundIsRefused()
    {
        using var context = Context();
        var round = RefinementRound.Create(
            TaskItemId.New(), 0, 3, 0, AnalystOptions.DefaultMaxManualRounds, false, Score.Create(5).Value, [], "Rationale.", AgentRunId.New(), Now).Value;

        await Assert.ThrowsAsync<InvalidOperationException>(() => new RefinementRoundRepository(context).UpdateAsync(round));
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ADetachedRunIsRefused()
    {
        using var context = Context();
        var run = AgentRun.Queue(TaskItemId.New(), AgentRunKind.Analyst, 1_000, RunLimits.Default, Actor.Agent(), Now).Value;

        await Assert.ThrowsAsync<InvalidOperationException>(() => new AgentRunRepository(context).UpdateAsync(run));
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ATrackedAggregateIsLeftToChangeDetection()
    {
        using var context = Context();
        var task = NewTask();
        context.Attach(task);

        await new TaskItemRepository(context).UpdateAsync(task);

        Assert.Equal(EntityState.Unchanged, context.Entry(task).State);
    }
}
