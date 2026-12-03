using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunQueriesTests
{
    [Fact] public async Task ListRunsIsNewestFirstWithCursorAndStatusFilter() { var f = new AgentApiServiceFixture(); var older = AgentRun.Queue(f.Task.Id, AgentRunKind.Analyst, 5, RunLimits.Default, TaskPilot.Domain.Common.ValueObjects.Actor.Human(f.User), AgentApiServiceFixture.Now).Value; var newer = AgentRun.Queue(f.Task.Id, AgentRunKind.Analyst, 5, RunLimits.Default, TaskPilot.Domain.Common.ValueObjects.Actor.Human(f.User), AgentApiServiceFixture.Now.AddMinutes(1)).Value; f.Runs.Items.Add(older); f.Runs.Items.Add(newer); var p1 = await f.RunQueries.ListAsync(f.Task.Id, 1, null, AgentRunStatus.Queued); Assert.Same(newer, Assert.Single(p1.Value.Items)); Assert.NotNull(p1.Value.NextCursor); var p2 = await f.RunQueries.ListAsync(f.Task.Id, 1, p1.Value.NextCursor, AgentRunStatus.Queued); Assert.Same(older, Assert.Single(p2.Value.Items)); }
    [Fact] public async Task GetRunOfInaccessibleTaskIsNotFound() { var f = new AgentApiServiceFixture(); var run = f.AddActiveRun(); f.Access.DeniedProjects.Add(f.Project.Id); var r = await f.RunQueries.GetAsync(run.Id); Assert.Equal(TaskErrors.NotFound, r.Error); }
}
