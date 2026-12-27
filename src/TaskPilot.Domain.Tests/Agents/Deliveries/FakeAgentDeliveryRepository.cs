using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

/// <summary>Deliveries in memory with the orders of the real repository. <see cref="Reads"/> shows who asked at all.</summary>
internal sealed class FakeAgentDeliveryRepository : IAgentDeliveryRepository
{
    public static readonly AgentDeliveryTiming Timing = new(DeliveryTestData.StaleAfter, AgentDeliveryTiming.DefaultPullRequestLimit);

    public List<AgentDelivery> Items { get; } = [];

    public int Reads { get; private set; }

    public Task<AgentDelivery?> GetByIdAsync(AgentDeliveryId id, CancellationToken cancellationToken = default) =>
        Read(Items.Find(d => d.Id == id));

    public Task AddAsync(AgentDelivery delivery, CancellationToken cancellationToken = default)
    {
        Items.Add(delivery);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(AgentDelivery delivery, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<AgentDelivery?> GetByRunAsync(AgentRunId runId, CancellationToken cancellationToken = default) =>
        Read(Items.Find(d => d.AgentRunId == runId));

    public Task<IReadOnlyList<AgentDelivery>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Read<IReadOnlyList<AgentDelivery>>([.. Items.Where(d => d.TaskItemId == taskItemId).OrderByDescending(d => d.CreatedAt)]);

    public Task<AgentDelivery?> GetLatestByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Read(Items.Where(d => d.TaskItemId == taskItemId).MaxBy(d => d.CreatedAt));

    public Task<AgentDelivery?> GetLatestPushAsync(
        RepositoryLinkId repositoryLinkId, BranchName branch, CancellationToken cancellationToken = default) =>
        Read(Items.Where(d => d.RepositoryLinkId == repositoryLinkId && d.Branch == branch && d.PushedAt is not null).MaxBy(d => d.PushedAt));

    public Task<IReadOnlyList<AgentDelivery>> GetStaleAsync(
        DateTimeOffset changedBefore, int max, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    private Task<T> Read<T>(T value)
    {
        Reads++;
        return Task.FromResult(value);
    }
}
