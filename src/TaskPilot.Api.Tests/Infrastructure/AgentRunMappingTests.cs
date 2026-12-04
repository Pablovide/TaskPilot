using Microsoft.EntityFrameworkCore;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Configurations.Agents;
using TaskPilot.Infrastructure.Persistence.Repositories.Agents;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>
/// 3.6 C6/C7 mapping of AgentRuns and RefinementRounds, checked on the generated schema and the translated stale query (no
/// database). The live GetStaleAsync test needs the lead's migration: NOT RUN in WS0 (see ws0-report.md).
/// </summary>
public sealed class AgentRunMappingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static TaskPilotDbContext Context() => new(new DbContextOptionsBuilder<TaskPilotDbContext>()
        .UseSqlServer("Server=unused;Database=unused")
        .Options);

    [Fact]
    public void TheRunTableHasTheNewColumnsWithTheirMaxLengths()
    {
        using var context = Context();

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("[LastHeartbeatAt] datetimeoffset(3) NULL", script, StringComparison.Ordinal);
        Assert.Contains("[Model] nvarchar(200) NULL", script, StringComparison.Ordinal);
        Assert.Contains("[PromptTemplate] nvarchar(100) NULL", script, StringComparison.Ordinal);
        Assert.Contains("[CancellationRequestedAt] datetimeoffset(3) NULL", script, StringComparison.Ordinal);
        Assert.Contains("[CancellationRequestedBy] uniqueidentifier NULL", script, StringComparison.Ordinal);
        Assert.Contains("FK_AgentRuns_Users_CancellationRequestedBy", script, StringComparison.Ordinal);
    }

    [Fact]
    public void ASingleActiveRunPerTaskIsGuardedByAFilteredUniqueIndex()
    {
        using var context = Context();

        var script = context.Database.GenerateCreateScript();

        Assert.Contains(
            $"CREATE UNIQUE INDEX [{AgentRunConfiguration.ActiveRunPerTaskIndex}] ON [agents].[AgentRuns] ([TaskItemId]) WHERE [Status] IN (0, 1);",
            script,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheStaleQueryHasAStatusAndQueuedAtIndex()
    {
        using var context = Context();

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("ON [agents].[AgentRuns] ([Status], [QueuedAt]);", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRoundTableHasTheRationaleColumnsAndRunReferences()
    {
        using var context = Context();

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("[Rationale] nvarchar(2000) NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("[EvaluationRationale] nvarchar(2000) NULL", script, StringComparison.Ordinal);
        Assert.Contains("[ProducedByRunId] uniqueidentifier NULL", script, StringComparison.Ordinal);
        Assert.Contains("[EvaluatedByRunId] uniqueidentifier NULL", script, StringComparison.Ordinal);
        Assert.Contains("FK_RefinementRounds_AgentRuns_ProducedByRunId", script, StringComparison.Ordinal);
        Assert.Contains("FK_RefinementRounds_AgentRuns_EvaluatedByRunId", script, StringComparison.Ordinal);
    }

    [Fact]
    public void GetStaleAsyncTranslatesToTheStatusPredicateWithCoalesceOldestFirst()
    {
        using var context = Context();
        var repository = new AgentRunRepository(context);

        var sql = repository.StaleQuery(Now, Now.AddMinutes(-1), 25).ToQueryString();

        Assert.Contains("COALESCE([a].[LastHeartbeatAt], [a].[StartedAt])", sql, StringComparison.Ordinal);
        Assert.Contains("[a].[Status] = CAST(0 AS tinyint)", sql, StringComparison.Ordinal);
        Assert.Contains("[a].[Status] = CAST(1 AS tinyint)", sql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY [a].[QueuedAt], [a].[Id]", sql, StringComparison.Ordinal);
        Assert.Contains("TOP(@", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStaleAsyncRejectsANonPositiveMax()
    {
        await using var context = Context();
        var repository = new AgentRunRepository(context);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.GetStaleAsync(Now, Now, 0));
    }
}
