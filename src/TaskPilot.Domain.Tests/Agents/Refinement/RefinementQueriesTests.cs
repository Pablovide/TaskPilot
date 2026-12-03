using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tests.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

public sealed class RefinementQueriesTests
{
    [Fact] public async Task ListRoundsReturnsAvailabilityWithReason() { var f = new AgentApiServiceFixture(); f.Providers.Stored = null; var r = await f.RefinementQueries.ListAsync(f.Task.Id); Assert.Empty(r.Value.Items); Assert.False(r.Value.Analyst.CanQueue); Assert.Equal("Agents.ProviderNotConfigured", r.Value.Analyst.Reason); }
}
