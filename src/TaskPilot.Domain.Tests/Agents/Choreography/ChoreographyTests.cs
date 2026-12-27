using TaskPilot.Domain.Agents.Choreography;
using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Memory;
using TaskPilot.Domain.Tests.Agents.Runs;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Choreography;

/// <summary>
/// P5, C15, C16 (ADR 0128): the rows 1, 2, 4, 5, 6 handlers and the run-summary writer, with their no-op and business-failure
/// branches. The task was handed to the agent by Grace (a human), so row 4 has a delegator.
/// </summary>
public sealed class ChoreographyTests
{
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeAgentRunRepository _runs = new();
    private readonly FakeAgentRunLog _log = new();
    private readonly PipelineFollowUps _followUps = new();
    private readonly Actor _grace = TaskTestData.Human();
    private readonly TaskItem _task;

    public ChoreographyTests()
    {
        _task = TaskTestData.TaskIn(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(_task.Assign(_grace, _grace, TaskTestData.Now));
        TaskTestData.AssertSuccess(_task.Reassign(
            Actor.Agent(), _grace, "Over to the agent", "Fix the greeting.", TaskTestData.Branch("tp-1-fix"), TaskTestData.Now));
        _task.ClearDomainEvents();
        _tasks.Items.Add(_task);
    }

    private AgentRun Add(AgentRun run)
    {
        _runs.Items.Add(run);
        return run;
    }

    private static AgentRunStatusChanged Last(AgentRun run) => run.DomainEvents.OfType<AgentRunStatusChanged>().Last();

    private static AgentRunStatusChanged First(AgentRun run, AgentRunStatus to) =>
        run.DomainEvents.OfType<AgentRunStatusChanged>().First(e => e.To == to);

    private StartTaskOnRunStarted Start() => new(_tasks, _log, _followUps);

    private SendTaskToReviewOnRunSucceeded Review() => new(_tasks, _log, _followUps);

    private HandBackTaskOnMissingContext HandBack() => new(_tasks, _runs, _log, _followUps);

    private FlagTaskBlockedOnRunEscalated Flag() => new(_tasks, _runs, _log, _followUps);

    private AddRunSummaryOnPipelineRunFinished Summary() => new(_tasks, _runs, _log);

    private void MoveToDoing() => TaskTestData.AssertSuccess(_task.StartDoing(Actor.Agent(), TaskTestData.Now));

    [Fact]
    public async Task StartTaskOnRunStartedToDoToDoing()
    {
        var run = Add(PipelineRuns.Running(_task.Id));

        TaskTestData.AssertSuccess(await Start().HandleAsync(First(run, AgentRunStatus.Running)));

        Assert.Equal(TaskStatus.Doing, _task.Status);
        var moved = Assert.Single(_task.DomainEvents.OfType<TaskStatusChanged>());
        Assert.Equal((TaskStatus.ToDo, TaskStatus.Doing, Actor.Agent()), (moved.From, moved.To, moved.ChangedBy));
        Assert.Contains(_task, _tasks.Updated);
        Assert.Empty(_log.Warnings);
    }

    [Fact]
    public async Task StartTaskOnRunStartedAlreadyDoingNoOp()
    {
        MoveToDoing();
        _task.ClearDomainEvents();
        var run = Add(PipelineRuns.Running(_task.Id));

        TaskTestData.AssertSuccess(await Start().HandleAsync(First(run, AgentRunStatus.Running)));

        Assert.Equal(TaskStatus.Doing, _task.Status);
        Assert.Empty(_task.DomainEvents);
        Assert.Empty(_log.Warnings);
        Assert.Null(_followUps.For(run.Id));
    }

    [Fact]
    public async Task StartTaskOnRunStartedBlockedIsLoggedNotRolledBack()
    {
        TaskTestData.AssertSuccess(_task.FlagBlocked("waiting", _grace, TaskTestData.Now));
        var run = Add(PipelineRuns.Running(_task.Id));

        var result = await Start().HandleAsync(First(run, AgentRunStatus.Running));

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.ToDo, _task.Status);
        Assert.Equal([ChoreographyEvents.StartTaskNotApplied], _log.Warnings);
    }

    [Fact]
    public async Task SendToReviewOnSucceededDoingToReview()
    {
        MoveToDoing();
        var run = Add(PipelineRuns.Succeeded(_task.Id));

        TaskTestData.AssertSuccess(await Review().HandleAsync(Last(run)));

        Assert.Equal(TaskStatus.Review, _task.Status);
        Assert.Equal(Actor.Agent(), _task.DomainEvents.OfType<TaskStatusChanged>().Last().ChangedBy);
        Assert.Null(_followUps.For(run.Id));
    }

    [Fact]
    public async Task SendToReviewOnSucceededAlreadyMovedNoOp()
    {
        var run = Add(PipelineRuns.Succeeded(_task.Id));

        TaskTestData.AssertSuccess(await Review().HandleAsync(Last(run)));

        Assert.Equal(TaskStatus.ToDo, _task.Status);
        Assert.Empty(_log.Warnings);
        Assert.Null(_followUps.For(run.Id));
    }

    [Fact]
    public async Task SendToReviewOnSucceededBlockedRecordsFollowUpRunStaysSucceeded()
    {
        MoveToDoing();
        TaskTestData.AssertSuccess(_task.FlagBlocked("Waiting for the design review", _grace, TaskTestData.Now));
        var run = Add(PipelineRuns.Succeeded(_task.Id));

        var result = await Review().HandleAsync(Last(run));

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Doing, _task.Status);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.NotNull(run.Proposal);
        Assert.Equal("not-applied:Tasks.Blocked", _followUps.For(run.Id));
        Assert.Equal([ChoreographyEvents.SendToReviewNotApplied], _log.Warnings);
    }

    [Fact]
    public async Task HandBackGoesToTheLatestDelegatorWhateverTheLoadOrder()
    {
        var ada = TaskTestData.Human();
        TaskTestData.AssertSuccess(_task.Reassign(ada, ada, "Taking it back.", null, TaskTestData.Branch("tp-1-fix"), TaskTestData.Now.AddMinutes(1)));
        TaskTestData.AssertSuccess(_task.Reassign(Actor.Agent(), ada, "Second try.", "BRAVO", TaskTestData.Branch("tp-1-fix"), TaskTestData.Now.AddMinutes(2)));
        MoveToDoing();
        TaskTestData.ShuffleReassignments(_task);
        var run = Add(PipelineRuns.EscalatedMissingContext(_task.Id));

        TaskTestData.AssertSuccess(await HandBack().HandleAsync(Last(run)));

        Assert.Equal(ada, _task.Assignee);
    }

    [Fact]
    public async Task HandBackOnMissingContextBacklogAndReassignedToDelegatorWithQuestionInNote()
    {
        MoveToDoing();
        var run = Add(PipelineRuns.EscalatedMissingContext(_task.Id));

        TaskTestData.AssertSuccess(await HandBack().HandleAsync(Last(run)));

        Assert.Equal(TaskStatus.Backlog, _task.Status);
        Assert.Equal(_grace, _task.Assignee);
        var back = _task.Reassignments[^1];
        Assert.Equal((Actor.Agent(), _grace, Actor.Agent()), (back.From, back.To, back.By));
        Assert.Equal("tp-1-fix", back.Branch.Value);
        Assert.Null(back.Instruction);
        Assert.Equal(
            "Pipeline run escalated (MissingContext) after 1 stage. Question: Which greeting should the README show?",
            back.ContextNote);
        Assert.Null(_followUps.For(run.Id));
        Assert.Empty(_log.Warnings);
    }

    [Fact]
    public async Task MissingContextEscalationHandsTheTaskBackToTheDelegator()
    {
        await HandBackOnMissingContextBacklogAndReassignedToDelegatorWithQuestionInNote();
        Assert.Empty(_task.DomainEvents.OfType<TaskUnassigned>());
    }

    [Fact]
    public async Task HandBackNoteIsCappedAtTheReassignmentNoteLimit()
    {
        var run = PipelineRuns.Running(_task.Id);
        var question = new string('q', 6000);
        PipelineRuns.Stage(run, PipelineStage.Planner, $"{{\"plan\":\"x\",\"steps\":[],\"filesToRead\":[],\"filesToChange\":[],\"missingContext\":\"{question}\"}}", StageOutcome.MissingContext);

        Assert.True(HandBackTaskOnMissingContext.Note(run).Length <= HandBackTaskOnMissingContext.ContextNoteMaxLength);
    }

    [Fact]
    public async Task HandBackOnOtherEscalationsIsNotItsRow()
    {
        var run = Add(PipelineRuns.EscalatedLoopLimit(_task.Id));

        TaskTestData.AssertSuccess(await HandBack().HandleAsync(Last(run)));

        Assert.Equal(TaskStatus.ToDo, _task.Status);
        Assert.Equal(Actor.Agent(), _task.Assignee);
    }

    [Fact]
    public async Task FlagBlockedOnEscalatedKeepsAssigneeUsesRunReason()
    {
        MoveToDoing();
        var run = Add(PipelineRuns.EscalatedLoopLimit(_task.Id));

        TaskTestData.AssertSuccess(await Flag().HandleAsync(Last(run)));

        Assert.Equal(Actor.Agent(), _task.Assignee);
        Assert.Equal(TaskStatus.Doing, _task.Status);
        Assert.Equal(run.FailureReason, _task.Blocked!.Text);
        Assert.Equal("The reviewer bounced more than 3 times.", _task.Blocked.Text);
        var blocked = Assert.Single(_task.DomainEvents.OfType<TaskBlocked>());
        Assert.Equal(Actor.Agent(), blocked.BlockedBy);
    }

    [Fact]
    public async Task FlagBlockedOnEscalatedAlreadyBlockedNoOp()
    {
        TaskTestData.AssertSuccess(_task.FlagBlocked("Human reason", _grace, TaskTestData.Now));
        _task.ClearDomainEvents();
        var run = Add(PipelineRuns.EscalatedLoopLimit(_task.Id));

        TaskTestData.AssertSuccess(await Flag().HandleAsync(Last(run)));

        Assert.Equal("Human reason", _task.Blocked!.Text);
        Assert.Empty(_task.DomainEvents);
        Assert.Empty(_log.Warnings);
        Assert.Null(_followUps.For(run.Id));
    }

    [Fact]
    public async Task FlagBlockedOnMissingContextIsNotItsRow()
    {
        var run = Add(PipelineRuns.EscalatedMissingContext(_task.Id));

        TaskTestData.AssertSuccess(await Flag().HandleAsync(Last(run)));

        Assert.Null(_task.Blocked);
    }

    [Fact]
    public async Task CancelRunOnTaskBlockedHumanBlockRequestsCancellation()
    {
        var queued = Add(AgentRun.Queue(_task.Id, AgentRunKind.Pipeline, 1000, RunLimits.Default, _grace, TaskTestData.Now).Value);
        var human = _grace.UserId!.Value;

        TaskTestData.AssertSuccess(await new CancelRunOnTaskBlocked(_runs, _log).HandleAsync(
            new TaskBlocked(_task.Id, "Stop", _grace, TaskTestData.Later)));

        Assert.Equal(AgentRunStatus.Cancelled, queued.Status);
        Assert.Equal(human, queued.CancellationRequestedBy);

        _runs.Items.Clear();
        var running = Add(PipelineRuns.Running(_task.Id));
        TaskTestData.AssertSuccess(await new CancelRunOnTaskBlocked(_runs, _log).HandleAsync(
            new TaskBlocked(_task.Id, "Stop", _grace, TaskTestData.Later)));

        // Running: the request is recorded; the 3.6 cancellation watcher finishes it cooperatively.
        Assert.Equal(AgentRunStatus.Running, running.Status);
        Assert.True(running.IsCancellationRequested);
        Assert.Equal(human, running.CancellationRequestedBy);
    }

    [Fact]
    public async Task CancelRunOnTaskBlockedAgentBlockNoOp()
    {
        var running = Add(PipelineRuns.Running(_task.Id));

        TaskTestData.AssertSuccess(await new CancelRunOnTaskBlocked(_runs, _log).HandleAsync(
            new TaskBlocked(_task.Id, "The reviewer bounced more than 3 times.", Actor.Agent(), TaskTestData.Later)));

        Assert.False(running.IsCancellationRequested);
    }

    [Fact]
    public async Task ChoreographyAnalystRunsIgnored()
    {
        var analyst = Add(PipelineRuns.Running(_task.Id, kind: AgentRunKind.Analyst));
        TaskTestData.AssertSuccess(await Start().HandleAsync(First(analyst, AgentRunStatus.Running)));
        TaskTestData.AssertSuccess(analyst.Escalate(EscalationKind.Blocked, AgentRunReasons.InvalidOutput, TaskTestData.Later));
        foreach (var handler in new TaskPilot.Domain.Common.Messaging.IDomainEventHandler<AgentRunStatusChanged>[] { Review(), HandBack(), Flag(), Summary() })
        {
            TaskTestData.AssertSuccess(await handler.HandleAsync(Last(analyst)));
        }

        TaskTestData.AssertSuccess(await new CancelRunOnTaskBlocked(_runs, _log).HandleAsync(
            new TaskBlocked(_task.Id, "Stop", _grace, TaskTestData.Later)));

        Assert.Equal(TaskStatus.ToDo, _task.Status);
        Assert.Null(_task.Blocked);
        Assert.Empty(_task.Summaries);
        Assert.Empty(_task.DomainEvents);
        Assert.Empty(_log.Warnings);
    }

    [Fact]
    public async Task SummaryHandlerWritesOncePerRun()
    {
        var run = Add(PipelineRuns.Succeeded(_task.Id));
        var finished = Last(run);

        TaskTestData.AssertSuccess(await Summary().HandleAsync(finished));
        TaskTestData.AssertSuccess(await Summary().HandleAsync(finished));

        var summary = Assert.Single(_task.Summaries);
        Assert.Equal((Actor.Agent(), SummaryOutcome.Completed, run.Id), (summary.Author, summary.Outcome, summary.RunId));
        Assert.Equal(TaskSummaryComposer.Compose(run, _task, _task.Reassignments[^1]).Body, summary.Body);
        Assert.StartsWith("Pipeline run completed:", summary.Body, StringComparison.Ordinal);
        Assert.Contains("Instruction: Fix the greeting.", summary.Body, StringComparison.Ordinal);
        var added = Assert.Single(_task.DomainEvents.OfType<TaskSummaryAdded>());
        Assert.Equal(run.Id, added.RunId);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("escalated")]
    [InlineData("cancelled")]
    public async Task SummaryHandlerCoversEveryTerminalState(string state)
    {
        var run = Add(state switch
        {
            "failed" => PipelineRuns.Failed(_task.Id),
            "escalated" => PipelineRuns.EscalatedLoopLimit(_task.Id),
            _ => PipelineRuns.CancelledWithoutStages(_task.Id),
        });

        TaskTestData.AssertSuccess(await Summary().HandleAsync(Last(run)));

        Assert.Equal(TaskSummaryComposer.OutcomeOf(run), Assert.Single(_task.Summaries).Outcome);
    }

    [Fact]
    public async Task SummaryHandlerIgnoresAnalystRuns()
    {
        var analyst = Add(PipelineRuns.Running(_task.Id, kind: AgentRunKind.Analyst));
        TaskTestData.AssertSuccess(analyst.Succeed(null, TaskTestData.Later));

        TaskTestData.AssertSuccess(await Summary().HandleAsync(Last(analyst)));

        Assert.Empty(_task.Summaries);
    }

    [Fact]
    public async Task SummaryHandlerIgnoresNonTerminalTransitions()
    {
        var run = Add(PipelineRuns.Running(_task.Id));

        TaskTestData.AssertSuccess(await Summary().HandleAsync(Last(run)));

        Assert.Empty(_task.Summaries);
    }
}
