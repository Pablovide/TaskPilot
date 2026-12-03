using System.Text.Json;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Domain.Tests.Common.Messaging;

public sealed class RepositoryMessagingTests
{
    [Fact]
    public void TheQueueHangsFromTheAgentExchangeWithItsOwnDeadLetterQueue()
    {
        Assert.Equal(AgentMessaging.Exchange, RepositoryMessaging.Exchange);
        Assert.Equal("repository-sync", RepositoryMessaging.Queue);
        Assert.Equal("repository-sync.dlq", RepositoryMessaging.DeadLetterQueue);
        Assert.Equal("repository-sync", RepositoryMessaging.RoutingKey);
        Assert.NotEqual(AgentMessaging.RoutingKey, RepositoryMessaging.RoutingKey);
    }

    [Fact]
    public void TheTwoMessageTypesAreNamedAfterTheirContracts()
    {
        Assert.Equal("SyncRepository", RepositoryMessaging.SyncRepositoryType);
        Assert.Equal("DeleteRepositoryClone", RepositoryMessaging.DeleteRepositoryCloneType);
    }

    [Fact]
    public void BothMessagesRoundTripAsJson()
    {
        var sync = new SyncRepository(ProjectId.New(), RepositoryLinkId.New(), new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero));
        var delete = new DeleteRepositoryClone(sync.ProjectId, sync.LinkId);

        Assert.Equal(sync, JsonSerializer.Deserialize<SyncRepository>(JsonSerializer.SerializeToUtf8Bytes(sync)));
        Assert.Equal(delete, JsonSerializer.Deserialize<DeleteRepositoryClone>(JsonSerializer.SerializeToUtf8Bytes(delete)));
    }

    [Theory]
    [InlineData(typeof(SyncRepository), "ProjectId,LinkId,RequestedAt")]
    [InlineData(typeof(DeleteRepositoryClone), "ProjectId,LinkId")]
    public void TheMessagesCarryNoUrlAndNoCredential(Type message, string properties) =>
        Assert.Equal(properties, string.Join(',', message.GetProperties().Select(p => p.Name)));
}
