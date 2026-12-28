using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// Creates the delivery of a Pipeline run in the unit of work that finishes it as Succeeded, and asks for its message after the
/// commit (G1, ADR 0168). Without agent push, without a link and in an archived project it does nothing. The task moves to Review
/// all the same.
/// </summary>
public sealed class CreateDeliveryOnRunSucceeded(
    ITaskItemRepository tasks,
    IAgentRunRepository runs,
    IProjectRepository projects,
    IAgentDeliveryRepository deliveries,
    IPostCommitMessages messages) : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent is not { Kind: AgentRunKind.Pipeline, To: AgentRunStatus.Succeeded })
        {
            return Result.Success();
        }

        var task = await tasks.GetByIdAsync(domainEvent.TaskItemId, cancellationToken);
        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        var project = task is null ? null : await projects.GetByIdAsync(task.ProjectId, cancellationToken);
        if (task is null || run is null || project is null || !AgentDeliveryRules.ShouldDeliver(run, project))
        {
            return Result.Success();
        }

        var link = project.RepositoryLink!;
        var proposal = run.Proposal!;
        var baseCommit = CommitSha.Create(proposal.BaseCommit);
        if (baseCommit.IsFailure)
        {
            return Result.Failure(baseCommit.Error);
        }

        var subject = CommitSubject.Create($"{project.Key.Value}-{task.Number.Value}", task.Title);
        if (subject.IsFailure)
        {
            return Result.Failure(subject.Error);
        }

        var created = AgentDelivery.Create(
            run.Id, task.Id, project.Id, link.Id, link.Url, proposal.Branch, link.DefaultBranch, baseCommit.Value, subject.Value,
            domainEvent.OccurredAt);
        if (created.IsFailure)
        {
            return Result.Failure(created.Error);
        }

        await deliveries.AddAsync(created.Value, cancellationToken);
        messages.Add(new DeliverAgentRun(created.Value.Id, created.Value.Attempt));
        return Result.Success();
    }
}
