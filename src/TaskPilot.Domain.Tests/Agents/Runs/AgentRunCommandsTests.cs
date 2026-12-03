using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tests.Agents.Providers;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunCommandsTests
{
    [Fact] public async Task CancelQueuedRunCancelsAtOnce() { var f = new AgentApiServiceFixture(); var run = f.AddActiveRun(); var r = await f.RunCommands.CancelAsync(run.Id, f.User, AgentApiServiceFixture.Now); Assert.True(r.IsSuccess); Assert.Equal(AgentRunStatus.Cancelled, run.Status); }
    [Fact] public async Task CancelRunningRunRequestsCancellation() { var f = new AgentApiServiceFixture(); var run = f.AddActiveRun(); run.Start(AgentApiServiceFixture.Now); var r = await f.RunCommands.CancelAsync(run.Id, f.User, AgentApiServiceFixture.Now.AddSeconds(1)); Assert.True(r.IsSuccess); Assert.True(run.IsCancellationRequested); Assert.Equal(AgentRunStatus.Running, run.Status); }
    [Fact] public async Task CancelTerminalRunIsRunNotActive() { var f = new AgentApiServiceFixture(); var run = f.AddActiveRun(); run.Start(AgentApiServiceFixture.Now); run.Succeed(null, AgentApiServiceFixture.Now); var r = await f.RunCommands.CancelAsync(run.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(AgentErrors.RunNotActive, r.Error); }
}
