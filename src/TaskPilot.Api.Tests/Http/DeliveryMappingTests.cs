using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Queries;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Http;

/// <summary>The delivery of a run and of a board card as the API shows it (G7, C4).</summary>
public sealed class DeliveryMappingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheCommitIsShownOnlyOnceItWasPushed()
    {
        var commit = CommitSha.Create(new string('b', 40)).Value;
        var delivery = AgentDelivery.Create(
            AgentRunId.New(), TaskItemId.New(), ProjectId.New(), RepositoryLinkId.New(), RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("feature/x").Value,
            BranchName.Create("main").Value, CommitSha.Create(new string('a', 40)).Value, CommitSubject.Create("TP-1", "x").Value, Now).Value;
        Assert.True(delivery.RecordCommit(commit, Now).IsSuccess);

        Assert.Equal(
            new AgentRunDeliveryDto(AgentDeliveryStatus.Pending, "feature/x", "main", null, null, null, null, Now), delivery.ToDto());

        Assert.True(delivery.MarkPushed(Now).IsSuccess);
        Assert.Equal((AgentDeliveryStatus.Pushed, commit.Value), (delivery.ToDto().Status, delivery.ToDto().CommitSha));
    }

    [Fact]
    public void TheBoardCardCarriesTheLastDeliveryOrNull()
    {
        var url = new Uri("https://github.com/org/repo/pull/12");
        var without = Card(null);
        var with = Card(new BoardDeliveryReadModel("Delivered", 12, url));

        Assert.Null(without.Delivery);
        Assert.Equal(new BoardDelivery(AgentDeliveryStatus.Delivered, 12, url), with.Delivery);

        static TaskCard Card(BoardDeliveryReadModel? delivery)
        {
            var card = new TaskCardReadModel(Guid.NewGuid(), "TP-1", 1, "t", null, null, null, null, ActorKind.Agent, null, TaskStatus.Review,
                false, null, null, Now, 1m, 1, 0, 0, Delivery: delivery);
            var board = new BoardReadModel(Guid.NewGuid(), "p", "TP", [new BoardColumnReadModel(TaskStatus.Review, [card])]).ToBoard();
            return board.Columns[0].Tasks[0];
        }
    }
}
