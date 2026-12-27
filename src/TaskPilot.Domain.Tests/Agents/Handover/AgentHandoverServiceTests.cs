using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Handover;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Handover;

/// <summary>
/// P3, C12, C13 (ADR 0127): the hand-over service's pre-checks in contract order, the single unit of work with publication after
/// commit, the first assignment, and the way back to a human. Names are the brief's without underscores (CA1707, WS0 DECISION 1).
/// </summary>
public sealed class AgentHandoverServiceTests
{
    private static void AssertFails(DomainError expected, Result<AssignTaskResult> result)
    {
        Assert.True(result.IsFailure, "Expected " + expected.Code);
        Assert.Equal(expected.Code, result.Error.Code);
        Assert.Equal(expected.Type, result.Error.Type);
    }

    private static void AssertNothingWritten(HandoverFixture f)
    {
        Assert.Equal(0, f.Uow.Saves);
        Assert.Empty(f.Dispatcher.Published);
        Assert.Empty(f.Task.Reassignments);
        Assert.DoesNotContain(f.Task.DomainEvents, e => e is TaskAssigned or TaskReassigned);
    }

    [Fact]
    public async Task HandoverArchivedProject409First()
    {
        var f = new HandoverFixture();
        f.Project.Archive();
        f.Providers.Stored = null;
        f.Task.FlagBlocked("waiting", f.User.Actor, HandoverFixture.Now);

        var result = await f.AssignAsync(HandoverFixture.ToAgent());

        AssertFails(ProjectErrors.Archived, result);
        AssertNothingWritten(f);
    }

    [Fact]
    public async Task HandoverNoProvider409ProviderNotConfigured()
    {
        var f = new HandoverFixture();
        f.Providers.Stored = null;

        var result = await f.AssignAsync(HandoverFixture.ToAgent());

        Assert.Equal("Agents.ProviderNotConfigured", result.Error.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        AssertNothingWritten(f);
    }

    [Fact]
    public async Task HandoverRepositoryNotSynced409()
    {
        var f = new HandoverFixture();
        // The link is queued for its first sync (C13 reads the project's link, not the clone).
        f.RelinkWithoutSync();
        f.Project.MarkSyncQueued(f.Project.RepositoryLink!.Id, HandoverFixture.Now);

        AssertFails(ProjectErrors.RepositoryNotSynced, await f.AssignAsync(HandoverFixture.ToAgent()));
        AssertNothingWritten(f);
    }

    // Closing any task of the project queues a sync (ADR 0160): it must not stop the hand-over of the others.
    [Theory]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    [InlineData(SyncStatus.Failed)]
    public async Task HandoverIsAllowedWhileALaterSyncIsPendingOrFailed(SyncStatus later)
    {
        var f = new HandoverFixture();
        var link = f.Project.RepositoryLink!;
        f.Project.MarkSyncQueued(link.Id, HandoverFixture.Now);
        if (later != SyncStatus.Queued) f.Project.MarkSyncStarted(link.Id, HandoverFixture.Now);
        if (later == SyncStatus.Failed) f.Project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, HandoverFixture.Now);
        Assert.Equal(later, link.SyncStatus);

        var result = await f.AssignAsync(HandoverFixture.ToAgent());

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.NotNull(result.Value.Run);
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public async Task HandoverTaskInBacklogOrReviewOrDone409AgentHandoverNotAllowed(TaskStatus status)
    {
        var f = new HandoverFixture(status);

        AssertFails(TaskErrors.AgentHandoverNotAllowed, await f.AssignAsync(HandoverFixture.ToAgent()));
        AssertNothingWritten(f);
    }

    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    public async Task HandoverFromToDoOrDoingIsAllowed(TaskStatus status)
    {
        var f = new HandoverFixture(status);

        var result = await f.AssignAsync(HandoverFixture.ToAgent());

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.NotNull(result.Value.Run);
    }

    [Fact]
    public async Task HandoverBlocked409TasksBlocked()
    {
        var f = new HandoverFixture();
        f.Task.FlagBlocked("waiting", f.User.Actor, HandoverFixture.Now);

        AssertFails(TaskErrors.Blocked, await f.AssignAsync(HandoverFixture.ToAgent()));
        AssertNothingWritten(f);
    }

    [Fact]
    public async Task HandoverActiveRun409RunAlreadyActive()
    {
        var f = new HandoverFixture();
        f.AddActiveRun(AgentRunKind.Analyst);

        AssertFails(AgentErrors.RunAlreadyActive, await f.AssignAsync(HandoverFixture.ToAgent()));
        Assert.Equal(0, f.Uow.Saves);
        Assert.Single(f.Runs.Items);
    }

    [Fact]
    public async Task HandoverPreChecksRunInContractOrder()
    {
        // A task failing every check answers the first; fixing one at a time walks C13's order.
        var f = new HandoverFixture(TaskStatus.Review);
        f.Task.FlagBlocked("waiting", f.User.Actor, HandoverFixture.Now);
        f.AddActiveRun();
        f.RelinkWithoutSync();
        f.Project.MarkSyncQueued(f.Project.RepositoryLink!.Id, HandoverFixture.Now);
        f.Providers.Stored = null;
        f.Project.Archive();
        var provider = HandoverFixture.NewProvider();

        AssertFails(TaskErrors.InstructionRequired, await f.AssignAsync(HandoverFixture.ToAgent(instruction: " ")));
        AssertFails(CommonErrors.BranchNameInvalid, await f.AssignAsync(HandoverFixture.ToAgent(branch: "bad branch")));
        AssertFails(ProjectErrors.Archived, await f.AssignAsync(HandoverFixture.ToAgent()));
        f.Project.Unarchive();
        Assert.Equal("Agents.ProviderNotConfigured", (await f.AssignAsync(HandoverFixture.ToAgent())).Error.Code);
        f.Providers.Stored = provider;
        AssertFails(ProjectErrors.RepositoryNotSynced, await f.AssignAsync(HandoverFixture.ToAgent()));
        f.CompleteSync();
        AssertFails(TaskErrors.AgentHandoverNotAllowed, await f.AssignAsync(HandoverFixture.ToAgent()));
        TaskTestData.AssertSuccess(f.Task.ReturnToDoing(f.User.Actor, HandoverFixture.Now));
        AssertFails(TaskErrors.Blocked, await f.AssignAsync(HandoverFixture.ToAgent()));
        TaskTestData.AssertSuccess(f.Task.ClearBlock(f.User.Actor, HandoverFixture.Now));
        AssertFails(AgentErrors.RunAlreadyActive, await f.AssignAsync(HandoverFixture.ToAgent()));
        f.Runs.Items.Clear();
        Assert.True((await f.AssignAsync(HandoverFixture.ToAgent())).IsSuccess);
    }

    [Fact]
    public async Task HandoverPreconditionFailedComesBeforeEveryValidationAndConflict()
    {
        var f = new HandoverFixture();
        f.Project.Archive();

        AssertFails(ConcurrencyErrors.PreconditionFailed, await f.AssignAsync(HandoverFixture.ToAgent(instruction: null), version: 7));
    }

    [Fact]
    public async Task HandoverInaccessibleTaskIsNotFound()
    {
        var f = new HandoverFixture();
        f.Access.AllowAll = false;

        AssertFails(TaskErrors.NotFound, await f.AssignAsync(HandoverFixture.ToAgent()));
    }

    [Fact]
    public async Task HandoverMissingInstruction400()
    {
        var f = new HandoverFixture();
        f.Project.Archive();

        var result = await f.AssignAsync(HandoverFixture.ToAgent(instruction: null));

        AssertFails(TaskErrors.InstructionRequired, result);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal(f.Ada, f.Task.Assignee);
        AssertNothingWritten(f);
    }

    [Fact]
    public async Task HandoverQueuesPipelineRunInOneUnitOfWorkThenPublishesAfterCommit()
    {
        var f = new HandoverFixture();

        var result = await f.AssignAsync(HandoverFixture.ToAgent());

        Assert.True(result.IsSuccess);
        var run = Assert.IsType<AgentRun>(result.Value.Run);
        Assert.Equal(AgentRunKind.Pipeline, run.Kind);
        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Equal(PipelineStage.Planner, run.NextStage);
        Assert.Same(run, Assert.Single(f.Runs.Items));
        Assert.Equal(1, f.Uow.Saves);
        Assert.Equal((run.Id, 0), Assert.Single(f.Dispatcher.Published));
        Assert.Equal(Actor.Agent(), f.Task.Assignee);
        var handover = Assert.Single(f.Task.Reassignments);
        Assert.Equal((f.Ada, Actor.Agent(), f.User.Actor), (handover.From, handover.To, handover.By));
        Assert.Equal("Fix the login redirect.", handover.Instruction);
        Assert.Equal("Please implement it", handover.ContextNote);
        Assert.Equal("tp-1-fix-login", handover.Branch.Value);
        var queued = Assert.Single(run.DomainEvents.OfType<AgentRunQueued>());
        Assert.Equal(f.User.Actor, queued.Actor);
        Assert.Equal("ALP-1", result.Value.Task.Key);
        Assert.Contains(f.Task, f.Tasks.Updated);
    }

    [Fact]
    public async Task HandoverStillSucceedsWhenThePublicationFails()
    {
        var f = new HandoverFixture();
        f.Dispatcher.Fail = true;

        var result = await f.AssignAsync(HandoverFixture.ToAgent());

        Assert.True(result.IsSuccess);
        Assert.Contains(AgentHandoverService.PublishFailedEvent, f.Log.Warnings);
    }

    [Fact]
    public async Task HandoverCopiesProfileAndBudget()
    {
        // The profile is copied from configuration, not defaulted: Full (refused at startup, C18) shows the copy.
        var f = new HandoverFixture { Options = PipelineOptions.Default with { Profile = PipelineProfile.Full } };
        var service = new AgentHandoverService(
            new ProjectAccessGuard(f.Projects, f.Tasks, f.Access), f.Runs, f.Tasks, f.Providers, f.Uow, f.ReadStore, f.Dispatcher,
            f.Log, f.Options, f.DeliveryCheck);

        var run = (await service.AssignAsync(f.Task.Id, 1, HandoverFixture.ToAgent(), f.User, HandoverFixture.Now)).Value.Run!;

        Assert.Equal(PipelineProfile.Full, run.Limits.Profile);
        Assert.Equal(8000, run.TokenBudget);
        Assert.Equal(RunLimits.DefaultMaxReviewCycles, run.Limits.MaxReviewCycles);

        var minimal = new HandoverFixture();
        var defaultRun = (await minimal.AssignAsync(HandoverFixture.ToAgent())).Value.Run!;
        Assert.Equal(PipelineProfile.Minimal, defaultRun.Limits.Profile);
    }

    [Fact]
    public async Task HandoverIndexRaceMapsToRunAlreadyActive()
    {
        var f = new HandoverFixture();
        f.Uow.NextError = ConcurrencyErrors.PreconditionFailed;
        // Another request committed its run between our pre-check and our save.
        f.Runs.Items.Add(AgentRun.Queue(f.Task.Id, AgentRunKind.Pipeline, 4000, RunLimits.Default, f.User.Actor, HandoverFixture.Now).Value);
        var raced = new RacingRuns(f);

        var result = await raced.Service.AssignAsync(f.Task.Id, 1, HandoverFixture.ToAgent(), f.User, HandoverFixture.Now);

        AssertFails(AgentErrors.RunAlreadyActive, result);
        Assert.Empty(f.Dispatcher.Published);
    }

    [Fact]
    public async Task HandoverVersionConflictWithoutAnActiveRunStays412()
    {
        var f = new HandoverFixture();
        f.Uow.NextError = ConcurrencyErrors.PreconditionFailed;
        var raced = new RacingRuns(f, competitorRun: false);

        var result = await raced.Service.AssignAsync(f.Task.Id, 1, HandoverFixture.ToAgent(), f.User, HandoverFixture.Now);

        AssertFails(ConcurrencyErrors.PreconditionFailed, result);
    }

    [Fact]
    public async Task HandoverWithoutContextNoteSucceeds()
    {
        var f = new HandoverFixture(assigned: false);

        var result = await f.AssignAsync(HandoverFixture.ToAgent(note: "  "));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.NotNull(result.Value.Run);
        var events = f.Task.DomainEvents.ToList();
        var assigned = Assert.IsType<TaskAssigned>(events[0]);
        Assert.Equal((f.User.Actor, f.User.Actor), (assigned.Assignee, assigned.By));
        var reassigned = Assert.IsType<TaskReassigned>(events[1]);
        Assert.Equal((f.User.Actor, Actor.Agent()), (reassigned.From, reassigned.To));
        var handover = Assert.Single(f.Task.Reassignments);
        Assert.Null(handover.ContextNote);
        Assert.Equal(1, f.Uow.Saves);
        Assert.Single(f.Dispatcher.Published);
    }

    [Fact]
    public async Task HandoverFirstAssignmentToAgentWritesNoPlaceholderNote()
    {
        var f = new HandoverFixture(TaskStatus.ToDo, assigned: false);
        var result = await f.AssignAsync(HandoverFixture.ToAgent(note: null));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Null(Assert.Single(f.Task.Reassignments).ContextNote);
    }

    [Fact]
    public async Task HandoverToTheAgentFromAnUnassignedToDoTaskUsesTheFirstAssignmentPath()
    {
        var f = new HandoverFixture(TaskStatus.ToDo, assigned: false);
        var result = await f.AssignAsync(HandoverFixture.ToAgent(note: null));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Null(Assert.Single(f.Task.Reassignments).ContextNote);
        Assert.Equal(Actor.Agent(), f.Task.Assignee);
    }

    [Fact]
    public async Task FirstAssignmentToAgentRunsTheSamePreChecks()
    {
        var f = new HandoverFixture(TaskStatus.Backlog, assigned: false);

        AssertFails(TaskErrors.InstructionRequired, await f.AssignAsync(HandoverFixture.ToAgent(instruction: null)));
        AssertFails(TaskErrors.AgentHandoverNotAllowed, await f.AssignAsync(HandoverFixture.ToAgent(note: null)));
        Assert.Null(f.Task.Assignee);
    }

    [Fact]
    public async Task AgentToHumanWithActiveRun409AgentRunActive()
    {
        var f = AssignedToAgent();
        f.AddActiveRun(AgentRunKind.Analyst);

        var result = await f.AssignAsync(new AssignTaskInput(f.Ada, "Taking it back", null));

        AssertFails(TaskErrors.AgentRunActive, result);
        Assert.Equal(Actor.Agent(), f.Task.Assignee);
        Assert.True(f.Runs.Items[0].IsActive);
        Assert.Equal(0, f.Uow.Saves);
    }

    [Fact]
    public async Task AgentToHumanValidatesTheRequestBeforeTheRunCheck()
    {
        var f = AssignedToAgent();
        f.AddActiveRun();

        AssertFails(CommonErrors.BranchNameInvalid, await f.AssignAsync(new AssignTaskInput(f.Ada, "back", "bad branch")));
        AssertFails(TaskErrors.AgentRunActive, await f.AssignAsync(new AssignTaskInput(f.Ada, "back", null)));
    }

    [Fact]
    public async Task AgentToHumanWithoutActiveRunReassigns()
    {
        var f = AssignedToAgent();
        var finished = f.AddActiveRun();
        TaskTestData.AssertSuccess(finished.RequestCancellation(f.User.UserId, HandoverFixture.Now));

        var result = await f.AssignAsync(new AssignTaskInput(f.Ada, "Taking it back", "tp-1-human"));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Null(result.Value.Run);
        Assert.Equal(f.Ada, f.Task.Assignee);
        var back = f.Task.Reassignments[^1];
        Assert.Equal((Actor.Agent(), f.Ada, "Taking it back", "tp-1-human"), (back.From, back.To, back.ContextNote, back.Branch.Value));
        Assert.Null(back.Instruction);
        Assert.Equal(1, f.Uow.Saves);
        Assert.Empty(f.Dispatcher.Published);
    }

    [Fact]
    public async Task HumanToHumanUnchanged()
    {
        var f = new HandoverFixture();
        var grace = Actor.Human(UserId.New());
        var commands = new TaskCommands(
            new TaskWriteGuard(new ProjectAccessGuard(f.Projects, f.Tasks, f.Access), f.Uow), f.Tasks, f.Projects,
            new FakeRefinementRoundRepository(), f.Access, f.Uow, f.ReadStore, f.Service, new TaskPilot.Domain.Tests.Tasks.Commands.Fakes.FakeCommandAgentRunRepository());

        var result = await commands.AssignAsync(f.Task.Id, 1, new AssignTaskInput(grace, "Over to you", "tp-1-grace", "ignored"), f.User, HandoverFixture.Now);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Null(result.Value.Run);
        Assert.Equal(grace, f.Task.Assignee);
        var reassignment = Assert.Single(f.Task.Reassignments);
        Assert.Null(reassignment.Instruction);
        Assert.Empty(f.Runs.Items);
        Assert.Empty(f.Dispatcher.Published);
    }

    private static HandoverFixture AssignedToAgent()
    {
        var f = new HandoverFixture(assigned: false);
        TaskTestData.AssertSuccess(f.Task.Assign(Actor.Agent(), f.User.Actor, HandoverFixture.Now));
        f.Task.ClearDomainEvents();
        return f;
    }

    /// <summary>
    /// The race of C12: the pre-check sees no active run, the save fails on the filtered index, the re-read after the discard sees the
    /// competitor's run (or none, for a plain version conflict).
    /// </summary>
    private sealed class RacingRuns : IAgentRunRepository
    {
        private readonly HandoverFixture _f;
        private readonly bool _competitorRun;
        private int _activeReads;

        public RacingRuns(HandoverFixture f, bool competitorRun = true)
        {
            _f = f;
            _competitorRun = competitorRun;
            Service = new AgentHandoverService(
                new ProjectAccessGuard(f.Projects, f.Tasks, f.Access), this, f.Tasks, f.Providers, f.Uow, f.ReadStore, f.Dispatcher,
                f.Log, f.Options, f.DeliveryCheck);
        }

        public AgentHandoverService Service { get; }

        public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) => _f.Runs.GetByIdAsync(id, cancellationToken);

        public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AgentRun>>(_activeReads++ == 0 || !_competitorRun
                ? []
                : [.. _f.Runs.Items.Where(r => r.TaskItemId == taskItemId && r.IsActive)]);

        public Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
            _f.Runs.GetByTaskAsync(taskItemId, cancellationToken);

        public Task<IReadOnlyList<AgentRun>> GetStaleAsync(
            DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AgentRun>>([]);
    }
}
