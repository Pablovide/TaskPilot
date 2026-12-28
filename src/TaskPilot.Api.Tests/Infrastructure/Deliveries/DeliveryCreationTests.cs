using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure.Deliveries;

/// <summary>G1: which succeeded runs get a delivery, in the unit of work that finishes them.</summary>
public sealed class DeliveryCreationTests
{
    [Fact]
    public async Task ASucceededRunCreatesADeliveryAndAMessage()
    {
        await using var h = new DeliveryHarness();

        var run = await h.SucceedRunAsync();

        var delivery = h.Delivery;
        Assert.Equal((run.Id, h.Task.Id, h.Project.Id, h.Link.Id), (delivery.AgentRunId, delivery.TaskItemId, delivery.ProjectId, delivery.RepositoryLinkId));
        Assert.Equal(
            (AgentDeliveryStatus.Pending, DeliveryHarness.Branch, "main", run.Proposal!.BaseCommit, "DLV-1: Add retry"),
            (delivery.Status, delivery.Branch.Value, delivery.TargetBranch.Value, delivery.BaseCommit.Value, delivery.CommitSubject.Value));
        Assert.Equal([new DeliverAgentRun(delivery.Id, 1)], h.Messages);
        Assert.Equal(1, h.Memory.Saves);
        Assert.Empty(h.DeliveryActivity);
    }

    [Fact]
    public async Task NoDeliveryWithPushDisabled()
    {
        await using var h = new DeliveryHarness(push: false);

        await h.SucceedRunAsync();

        AssertNoDelivery(h);
    }

    [Fact]
    public async Task NoDeliveryWithoutALink()
    {
        await using var h = new DeliveryHarness(linked: false);

        await h.SucceedRunAsync();

        AssertNoDelivery(h);
    }

    [Fact]
    public async Task NoDeliveryForAnArchivedProject()
    {
        await using var h = new DeliveryHarness();
        h.ChangeProject(p => DeliveryHarness.Ok(p.Archive()));

        await h.SucceedRunAsync();

        AssertNoDelivery(h);
    }

    [Fact]
    public async Task NoDeliveryForAnalystOrFailedRuns()
    {
        await using var h = new DeliveryHarness();
        var analyst = AgentRun.Queue(h.Task.Id, AgentRunKind.Analyst, 1000, RunLimits.Default, Actor.Human(UserId.New()), h.Now).Value;
        DeliveryHarness.Ok(analyst.Start(h.Now));
        analyst.ClearDomainEvents();

        await h.EndRunAsync(analyst, r => r.Succeed(null, h.Now));
        await h.EndRunAsync(h.NewRun(), r => r.Fail(AgentRunReasons.Unexpected, h.Now));
        await h.EndRunAsync(h.NewRun(), r => r.Escalate(EscalationKind.Blocked, AgentRunReasons.InvalidOutput, h.Now));
        await h.EndRunAsync(h.NewRun(), r => r.Cancel(Actor.Agent(), h.Now));

        Assert.Empty(h.Memory.Deliveries);
        Assert.Empty(h.Messages);
        Assert.Equal(4, h.Memory.Activity.Count(e => e.Type == ActivityType.AgentRunFinished));
    }

    [Theory]
    [InlineData(PipelineProfile.Minimal)]
    [InlineData(PipelineProfile.Full)]
    public async Task MinimalAndFullRunsBothDeliver(PipelineProfile profile)
    {
        await using var h = new DeliveryHarness();

        await h.SucceedRunAsync(profile: profile);
        await h.RunQueueAsync();

        Assert.Equal(AgentDeliveryStatus.Delivered, h.Delivery.Status);
    }

    [Fact]
    public async Task TheTaskMovesToReviewWithADelivery()
    {
        await using var h = new DeliveryHarness();

        await h.SucceedRunAsync();

        // At once: the delivery has not even started.
        Assert.Equal(TaskStatus.Review, h.Task.Status);
        Assert.Equal(AgentDeliveryStatus.Pending, h.Delivery.Status);
        Assert.Empty(h.Host.Calls);

        h.Host.PushError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.PermissionDenied);
        await h.RunQueueAsync();
        Assert.Equal(AgentDeliveryStatus.Failed, h.Delivery.Status);
        Assert.Equal(TaskStatus.Review, h.Task.Status);
    }

    private static void AssertNoDelivery(DeliveryHarness h)
    {
        Assert.Empty(h.Memory.Deliveries);
        Assert.Empty(h.Messages);
        Assert.Equal(TaskStatus.Review, h.Task.Status);
    }
}
