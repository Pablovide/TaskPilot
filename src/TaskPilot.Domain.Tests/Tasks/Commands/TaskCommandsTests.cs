using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.Commands;

/// <summary>
/// Local read store (WS1): builds the TaskDetailReadModel from the aggregate the fake repository holds and the version the fake
/// unit of work reports, so a test sees what the re-read after a save would return. WS0's FakeTaskReadStore needs the model up
/// front, which a created task cannot provide.
/// </summary>
internal sealed class RepositoryBackedReadStore(FakeTaskItemRepository tasks, FakeOptimisticUnitOfWork unitOfWork) : ITaskReadStore
{
    public bool Hidden { get; set; }

    public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var task = tasks.Items.FirstOrDefault(t => t.Id.Value == taskId);
        if (task is null || Hidden)
        {
            return Task.FromResult<TaskDetailReadModel?>(null);
        }

        return Task.FromResult<TaskDetailReadModel?>(new TaskDetailReadModel(
            task.Id.Value, task.ProjectId.Value, "Alpha", "ALP", "ALP-" + task.Number.Value, task.Number.Value, task.Title,
            task.Description, task.Status, task.Position, unitOfWork.GetLoadedVersion(task), task.Reporter.Kind,
            task.Reporter.UserId?.Value, "Reporter", task.Assignee?.Kind, task.Assignee?.UserId?.Value, null, task.Score?.Value,
            task.WorkingBranch?.Value, task.Blocked is not null, task.Blocked?.Text, null, task.ReportedAt, task.UpdatedAt,
            task.ResolvedAt, [], []));
    }

    public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<CommentReadModel?> GetCommentAsync(
        Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

/// <summary>
/// Local access fake (WS1): the current user always has access (like WS0's default) while the access of OTHER users is a
/// controlled set, which WS0's fake cannot express (AllowAll = false also hides the project from the current user).
/// </summary>
internal sealed class AssigneeAccessGate(FakeProjectAccessService current) : IProjectAccessService
{
    public HashSet<(ProjectId Project, UserId User)>? Allowed { get; set; }

    public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) =>
        current.CanAccessAsync(projectId, cancellationToken);

    public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Allowed is null || Allowed.Contains((projectId, userId)));
}

/// <summary>Records the agent paths TaskCommands delegates (C12) and answers a fixed failure.</summary>
internal sealed class RecordingAgentAssignment : IAgentAssignment
{
    public Result<AssignTaskResult> Answer { get; } = Result.Failure<AssignTaskResult>(TaskErrors.AgentRunActive);

    public List<(TaskItemId TaskId, long Version, AssignTaskInput Input)> Calls { get; } = [];

    public Task<Result<AssignTaskResult>> AssignAsync(
        TaskItemId taskId, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((taskId, expectedVersion, input));
        return Task.FromResult(Answer);
    }
}

public class TaskCommandsTests
{
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeRefinementRoundRepository _rounds = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeOptimisticUnitOfWork _unitOfWork = new();
    private readonly DateTimeOffset Now = TaskTestData.Later;
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly CommandUser _user = new(UserId.New(), false);
    private readonly RepositoryBackedReadStore _readStore;
    private readonly AssigneeAccessGate _assigneeAccess;
    private readonly RecordingAgentAssignment _agentAssignment = new();
    private readonly FakeCommandAgentRunRepository _runs = new();
    private readonly TaskCommands _commands;
    private int _nextNumber = 1;

    public TaskCommandsTests()
    {
        _projects.Items.Add(_project);
        _readStore = new RepositoryBackedReadStore(_tasks, _unitOfWork);
        _assigneeAccess = new AssigneeAccessGate(_access);
        var guard = new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _assigneeAccess), _unitOfWork);
        _commands = new TaskCommands(guard, _tasks, _projects, _rounds, _assigneeAccess, _unitOfWork, _readStore, _agentAssignment, _runs);
    }

    private TaskItem AddTask(TaskStatus status = TaskStatus.Backlog, Actor? assignee = null, decimal position = 1m)
    {
        var task = TaskItem.Create(
            _project.Id, TaskNumber.Create(_nextNumber++).Value, "Fix login", "Details", TaskTestData.Human(), position,
            TaskTestData.Now).Value;
        var actor = _user.Actor;
        if (status >= TaskStatus.ToDo)
        {
            TaskTestData.AssertSuccess(task.PromoteToToDo(TaskTestData.Ready(task.Id), actor, TaskTestData.Now));
        }

        if (status >= TaskStatus.Doing)
        {
            TaskTestData.AssertSuccess(task.Assign(assignee ?? actor, assignee ?? actor, TaskTestData.Now));
            TaskTestData.AssertSuccess(task.StartDoing(actor, TaskTestData.Now));
        }

        if (status >= TaskStatus.Review)
        {
            TaskTestData.AssertSuccess(task.SendToReview(actor, TaskTestData.Now));
        }

        if (status == TaskStatus.Done)
        {
            TaskTestData.AssertSuccess(task.Complete(actor, TaskTestData.Now));
        }

        task.ClearDomainEvents();
        _tasks.Items.Add(task);
        return task;
    }

    private static void AssertFailed<T>(DomainError expected, Result<T> result)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(expected, result.Error);
    }

    private void AssertNothingSaved() => Assert.Equal(0, _unitOfWork.SuccessfulSaves);

    // ----- shared guard branches, exercised through every If-Match operation -----

    public static TheoryData<string> Operations =>
        new() { "update", "move", "promote", "block", "unblock", "assign" };

    private Task<Result<TaskDetailReadModel>> Run(string operation, TaskItemId id, long version) => operation switch
    {
        "update" => _commands.UpdateAsync(id, version, new UpdateTaskInput(true, "New", false, null, null), _user, Now),
        "move" => _commands.MoveAsync(id, version, new MoveTaskInput(TaskStatus.ToDo, null, 3), _user, Now),
        "promote" => _commands.PromoteAsync(id, version, RefinementRoundId.New(), _user, Now),
        "block" => _commands.BlockAsync(id, version, "waiting", _user, Now),
        "unblock" => _commands.UnblockAsync(id, version, _user, Now),
        "assign" => AssignTaskAsync(id, version, new AssignTaskInput(Actor.Human(UserId.New()), null, null)),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    private async Task<Result<TaskDetailReadModel>> AssignTaskAsync(TaskItemId id, long version, AssignTaskInput input)
    {
        var result = await _commands.AssignAsync(id, version, input, _user, Now);
        return result.IsFailure ? Result.Failure<TaskDetailReadModel>(result.Error) : Result.Success(result.Value.Task);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task UnknownTaskIsNotFound(string operation)
    {
        AssertFailed(TaskErrors.NotFound, await Run(operation, TaskItemId.New(), 1));
        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task NoProjectAccessIsNotFound(string operation)
    {
        var task = AddTask();
        _access.DeniedProjects.Add(_project.Id);

        AssertFailed(TaskErrors.NotFound, await Run(operation, task.Id, 1));
        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task ArchivedProjectIsRefused(string operation)
    {
        var task = AddTask();
        _project.Archive();

        AssertFailed(ProjectErrors.Archived, await Run(operation, task.Id, 1));
        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task StaleVersionIsRefusedBeforeAnyDomainRule(string operation)
    {
        var task = AddTask();
        _unitOfWork.SetVersion(task, 5);

        AssertFailed(ConcurrencyErrors.PreconditionFailed, await Run(operation, task.Id, 4));
        AssertNothingSaved();
        Assert.Equal(TaskStatus.Backlog, task.Status);
    }

    [Theory]
    [InlineData("update")]
    [InlineData("block")]
    [InlineData("assign")]
    public async Task ConcurrentWriteOnSaveIsPreconditionFailed(string operation)
    {
        var task = AddTask();
        _unitOfWork.FailNextSaves = 1;

        AssertFailed(ConcurrencyErrors.PreconditionFailed, await Run(operation, task.Id, 1));
    }

    [Fact]
    public async Task DoneMoveWithAStaleTaskVersionIsStillRefused()
    {
        var task = AddTask(TaskStatus.Review);
        _unitOfWork.SetVersion(task, 5);

        var result = await _commands.MoveAsync(task.Id, 4, new MoveTaskInput(TaskStatus.Done, null, null), _user, Now);

        AssertFailed(ConcurrencyErrors.PreconditionFailed, result);
        Assert.Equal(0, _unitOfWork.SaveAttempts);
        Assert.Equal(TaskStatus.Review, task.Status);
    }

    [Fact]
    public async Task MoveRetryNeverAdoptsATaskVersionWrittenByAnother()
    {
        var task = AddTask(TaskStatus.Review);
        _unitOfWork.FailNextSaves = 1;
        _unitOfWork.OnDiscard = () => _unitOfWork.SetVersion(task, 2);

        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Done, null, null), _user, Now);

        AssertFailed(ConcurrencyErrors.PreconditionFailed, result);
        Assert.Equal(1, _unitOfWork.SaveAttempts);
    }

    // ----- CreateTask -----

    [Fact]
    public async Task CreateAppendsToTheEndOfBacklogAndReservesTheNumber()
    {
        AddTask(position: 4m);
        AddTask(TaskStatus.ToDo, position: 9m);
        var before = _project.NextTaskNumber;

        var result = await _commands.CreateAsync(_project.Id, "  New task ", " text ", _user, Now);

        Assert.True(result.IsSuccess);
        var created = Assert.Single(_tasks.Added);
        Assert.Equal(5m, created.Position);
        Assert.Equal("New task", created.Title);
        Assert.Equal(TaskStatus.Backlog, created.Status);
        Assert.Equal(_user.Actor, created.Reporter);
        Assert.Equal(before + 1, _project.NextTaskNumber);
        Assert.Contains(_project, _projects.Updated);
        Assert.Equal(created.Id.Value, result.Value.Id);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
        Assert.Equal(TaskTestData.Later, created.ReportedAt);
    }

    [Fact]
    public async Task CreateInAnEmptyBacklogStartsAtOne()
    {
        var result = await _commands.CreateAsync(_project.Id, "First", null, _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(1m, _tasks.Added.Single().Position);
        Assert.Equal(string.Empty, _tasks.Added.Single().Description);
    }

    [Fact]
    public async Task CreateInAnUnknownProjectIsNotFound()
    {
        AssertFailed(ProjectErrors.NotFound, await _commands.CreateAsync(ProjectId.New(), "T", null, _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task CreateWithoutAccessIsNotFound()
    {
        _access.DeniedProjects.Add(_project.Id);

        AssertFailed(ProjectErrors.NotFound, await _commands.CreateAsync(_project.Id, "T", null, _user, Now));
        Assert.Empty(_tasks.Added);
    }

    [Fact]
    public async Task CreateInAnArchivedProjectIsRefused()
    {
        _project.Archive();

        AssertFailed(ProjectErrors.Archived, await _commands.CreateAsync(_project.Id, "T", null, _user, Now));
        Assert.Empty(_tasks.Added);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task CreateWithoutATitleIsRefused(string? title)
    {
        AssertFailed(TaskErrors.TitleRequired, await _commands.CreateAsync(_project.Id, title, null, _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task CreateWithTooLongTextIsRefused()
    {
        AssertFailed(
            TaskErrors.TitleTooLong,
            await _commands.CreateAsync(_project.Id, new string('a', TaskItem.TitleMaxLength + 1), null, _user, Now));
        AssertFailed(
            TaskErrors.DescriptionTooLong,
            await _commands.CreateAsync(_project.Id, "T", new string('a', TaskItem.DescriptionMaxLength + 1), _user, Now));
        Assert.True((await _commands.CreateAsync(_project.Id, new string('a', TaskItem.TitleMaxLength), null, _user, Now)).IsSuccess);
    }

    [Fact]
    public async Task CreateRetriesAfterAConcurrentCreateAndThenSucceeds()
    {
        _unitOfWork.FailNextSaves = 2;

        var result = await _commands.CreateAsync(_project.Id, "Retry", null, _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, _unitOfWork.SaveAttempts);
        Assert.Equal(2, _unitOfWork.Discards);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
    }

    [Fact]
    public async Task CreateGivesUpWithAConflictAfterThreeAttempts()
    {
        _unitOfWork.FailNextSaves = 3;

        AssertFailed(ConcurrencyErrors.Conflict, await _commands.CreateAsync(_project.Id, "Retry", null, _user, Now));
        Assert.Equal(3, _unitOfWork.SaveAttempts);
        Assert.Equal(0, _unitOfWork.SuccessfulSaves);
    }

    [Fact]
    public async Task CreateAnswersNotFoundWhenTheReReadCannotSeeTheTask()
    {
        _readStore.Hidden = true;

        AssertFailed(TaskErrors.NotFound, await _commands.CreateAsync(_project.Id, "T", null, _user, Now));
    }

    // ----- UpdateTask -----

    [Fact]
    public async Task UpdateEditsTitleAndDescription()
    {
        var task = AddTask();

        var result = await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(true, " New ", true, "Body", null), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("New", task.Title);
        Assert.Equal("Body", task.Description);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
        Assert.Equal(1, _unitOfWork.LastExpectedVersion);
        Assert.Equal(2, result.Value.Version);
        Assert.Contains(task, _tasks.Updated);
    }

    [Fact]
    public async Task UpdateKeepsTheAbsentField()
    {
        var task = AddTask();

        await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(true, "Only title", false, null, null), _user, Now);
        Assert.Equal("Details", task.Description);

        await _commands.UpdateAsync(task.Id, 2, new UpdateTaskInput(false, null, true, "Only body", null), _user, Now);
        Assert.Equal("Only title", task.Title);
        Assert.Equal("Only body", task.Description);
    }

    [Fact]
    public async Task UpdateWithANullDescriptionClearsIt()
    {
        var task = AddTask();

        var result = await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(false, null, true, null, null), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, task.Description);
        Assert.Equal("Fix login", task.Title);
    }

    [Fact]
    public async Task UpdateWithANullTitleIsRefused()
    {
        var task = AddTask();

        AssertFailed(TaskErrors.TitleRequired, await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(true, null, false, null, null), _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task UpdateWithTooLongTextIsRefusedAndChangesNothing()
    {
        var task = AddTask();

        AssertFailed(
            TaskErrors.TitleTooLong,
            await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(true, new string('a', 201), false, null, null), _user, Now));
        AssertFailed(
            TaskErrors.DescriptionTooLong,
            await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(false, null, true, new string('a', 20001), null), _user, Now));
        Assert.Equal("Fix login", task.Title);
        AssertNothingSaved();
    }

    [Fact]
    public async Task UpdateWithAnEmptyPatchIsRefused()
    {
        var task = AddTask();

        AssertFailed(TaskCommandErrors.EmptyPatch, await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(false, null, false, null, null), _user, Now));
        Assert.Equal(ErrorType.Validation, TaskCommandErrors.EmptyPatch.Type);
        Assert.Equal("Validation.Failed", TaskCommandErrors.EmptyPatch.Code);
    }

    [Fact]
    public async Task UpdateMovesInsideTheColumn()
    {
        var task = AddTask(TaskStatus.ToDo, position: 3m);

        var result = await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(false, null, false, null, 2.5m), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(2.5m, task.Position);
        Assert.Equal(TaskStatus.ToDo, task.Status);
    }

    [Fact]
    public async Task UpdateAppliesBothEditsInOneSave()
    {
        var task = AddTask();

        var result = await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(true, "Both", false, null, 7m), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Both", task.Title);
        Assert.Equal(7m, task.Position);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
    }

    [Fact]
    public async Task UpdateOfADoneTaskIsClosed()
    {
        var task = AddTask(TaskStatus.Done);

        AssertFailed(TaskErrors.TaskClosed, await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(false, null, false, null, 2m), _user, Now));
        AssertFailed(TaskErrors.TaskClosed, await _commands.UpdateAsync(task.Id, 1, new UpdateTaskInput(true, "x", false, null, null), _user, Now));
    }

    // ----- MoveTask -----

    [Fact]
    public async Task MoveBacklogToToDoNeedsAScore()
    {
        var task = AddTask();

        AssertFailed(TaskErrors.ScoreRequired, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, null, null), _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task MoveBacklogToToDoRejectsAnInvalidScore()
    {
        var task = AddTask();

        AssertFailed(CommonErrors.ScoreInvalid, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, null, 4), _user, Now));
    }

    [Fact]
    public async Task MoveBacklogToToDoWithAScorePromotes()
    {
        var task = AddTask();
        AddTask(TaskStatus.ToDo, position: 6m);

        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, null, 5), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Equal(5, task.Score!.Value.Value);
        Assert.Equal(7m, task.Position);
        Assert.Equal(TaskStatus.ToDo, result.Value.Status);
        Assert.Equal(2, result.Value.Version);
    }

    [Fact]
    public async Task MoveBacklogToToDoWithoutScoreTaskHasScoreSucceeds()
    {
        var task = AddTask();
        TaskTestData.AssertSuccess(task.PromoteManually(Score.Create(5).Value, _user.Actor, Now));
        TaskTestData.AssertSuccess(task.ReturnToBacklog(_user.Actor, Now));
        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, null, null), _user, Now);
        Assert.True(result.IsSuccess);
        Assert.Equal(5, task.Score!.Value.Value);
    }

    [Fact]
    public async Task MoveBacklogToToDoWithoutScoreNoScoreReturnsScoreRequired() =>
        AssertFailed(TaskErrors.ScoreRequired, await _commands.MoveAsync(AddTask().Id, 1,
            new MoveTaskInput(TaskStatus.ToDo, null, null), _user, Now));

    [Theory]
    [InlineData(AgentRunStatus.Queued, AgentRunKind.Analyst)]
    [InlineData(AgentRunStatus.Queued, AgentRunKind.Pipeline)]
    [InlineData(AgentRunStatus.Running, AgentRunKind.Analyst)]
    [InlineData(AgentRunStatus.Running, AgentRunKind.Pipeline)]
    public async Task MoveStatusChangeWithActiveRunReturnsAgentRunActive(AgentRunStatus status, AgentRunKind kind)
    {
        var task = AddTask();
        var run = AgentRun.Queue(task.Id, kind, 1000, RunLimits.Default, _user.Actor, Now).Value;
        if (status == AgentRunStatus.Running) run.Start(Now);
        _runs.Active = [run];
        AssertFailed(TaskErrors.AgentRunActive, await _commands.MoveAsync(task.Id, 1,
            new MoveTaskInput(TaskStatus.ToDo, null, 3), _user, Now));
    }

    [Theory]
    [InlineData(AgentRunStatus.Queued, AgentRunKind.Analyst)]
    [InlineData(AgentRunStatus.Running, AgentRunKind.Pipeline)]
    public async Task MoveWithAnActiveRunIsRefusedAndKeepsTheAssignee(AgentRunStatus status, AgentRunKind kind)
    {
        var assignee = Actor.Human(UserId.New());
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(assignee, _user.Actor, TaskTestData.Now));
        var run = AgentRun.Queue(task.Id, kind, 1000, RunLimits.Default, _user.Actor, Now).Value;
        if (status == AgentRunStatus.Running) run.Start(Now);
        _runs.Active = [run];
        AssertFailed(TaskErrors.AgentRunActive, await _commands.MoveAsync(task.Id, 1,
            new MoveTaskInput(TaskStatus.Doing, null, null), _user, Now));
        Assert.Equal(assignee, task.Assignee);
    }

    [Fact]
    public async Task MoveReorderWithActiveRunIsAllowed()
    {
        var task = AddTask(TaskStatus.ToDo);
        _runs.Active = [AgentRun.Queue(task.Id, AgentRunKind.Pipeline, 1000, RunLimits.Default, _user.Actor, Now).Value];
        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, 4m, null), _user, Now);
        Assert.True(result.IsSuccess);
        Assert.Equal(4m, task.Position);
    }

    [Fact]
    public async Task MoveDoingToToDoCallsReturnToToDo()
    {
        var task = AddTask(TaskStatus.Doing);
        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, null, null), _user, Now);
        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.ToDo, task.Status);
    }

    [Fact]
    public async Task MoveDoneToBacklogReopens()
    {
        var task = AddTask(TaskStatus.Done);
        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Backlog, null, null), _user, Now);
        Assert.True(result.IsSuccess);
        Assert.Null(task.ResolvedAt);
    }

    [Fact]
    public async Task MovePreCheckOrderArchivedBeforeAgentRunActive()
    {
        var task = AddTask();
        _project.Archive();
        _runs.Active = [AgentRun.Queue(task.Id, AgentRunKind.Pipeline, 1000, RunLimits.Default, _user.Actor, Now).Value];
        AssertFailed(ProjectErrors.Archived, await _commands.MoveAsync(task.Id, 1,
            new MoveTaskInput(TaskStatus.ToDo, null, 3), _user, Now));
        Assert.Equal(0, _runs.ActiveLookups);
    }

    [Fact]
    public async Task MoveWithAnExplicitPositionUsesIt()
    {
        var task = AddTask();

        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, 0.5m, 3), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(0.5m, task.Position);
    }

    [Fact]
    public async Task MoveToAnEmptyColumnAppendsAtOne()
    {
        var task = AddTask(TaskStatus.Doing, position: 9m);

        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Review, null, null), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(1m, task.Position);
    }

    [Theory]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public async Task MoveFromBacklogAnywhereButToDoIsInvalid(TaskStatus to)
    {
        var task = AddTask();

        AssertFailed(TaskErrors.InvalidTransition, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(to, null, null), _user, Now));
    }

    [Fact]
    public async Task MoveToTheSameColumnWithPositionReorders()
    {
        var task = AddTask(TaskStatus.ToDo);

        Assert.True((await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, 2m, null), _user, Now)).IsSuccess);
        Assert.Equal(2m, task.Position);
    }

    [Theory]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    public async Task DoneCannotMoveForwardOrBackIntoDoing(TaskStatus to)
    {
        var task = AddTask(TaskStatus.Done);

        AssertFailed(TaskErrors.InvalidTransition, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(to, null, null), _user, Now));
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    public async Task DoneReopenThroughMoveWorks(TaskStatus to)
    {
        var task = AddTask(TaskStatus.Done);

        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(to, null, null), _user, Now);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(to, task.Status);
    }

    [Fact]
    public async Task MoveToDoingNeedsAnAssignee()
    {
        var task = AddTask(TaskStatus.ToDo);

        AssertFailed(TaskErrors.AssigneeRequired, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Doing, null, null), _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task MoveToDoingWithAnAssigneeStartsWork()
    {
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(Actor.Human(UserId.New()), Actor.Human(UserId.New()), TaskTestData.Now));

        var result = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Doing, null, null), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Doing, task.Status);
    }

    [Fact]
    public async Task MoveThroughReviewToDone()
    {
        var task = AddTask(TaskStatus.Doing);

        Assert.True((await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Review, null, null), _user, Now)).IsSuccess);
        var before = task.Position;

        // tasks.yaml: a move to Done ignores `position` and keeps the card where it is (review 1 #2).
        Assert.True((await _commands.MoveAsync(task.Id, 2, new MoveTaskInput(TaskStatus.Done, before + 4m, null), _user, Now)).IsSuccess);
        Assert.Equal(TaskStatus.Done, task.Status);
        Assert.Equal(before, task.Position);
    }

    [Fact]
    public async Task BlockedTaskCannotMoveForwardButCanMoveBack()
    {
        var task = AddTask(TaskStatus.Doing);
        TaskTestData.AssertSuccess(task.FlagBlocked("stuck", _user.Actor, TaskTestData.Now));

        AssertFailed(TaskErrors.Blocked, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Review, null, null), _user, Now));
        AssertNothingSaved();

        var back = await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Backlog, null, null), _user, Now);
        Assert.True(back.IsSuccess);
        Assert.Equal(TaskStatus.Backlog, task.Status);
    }

    [Fact]
    public async Task BlockedBacklogTaskCannotBePromoted()
    {
        var task = AddTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("stuck", _user.Actor, TaskTestData.Now));

        AssertFailed(TaskErrors.Blocked, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.ToDo, null, 3), _user, Now));
    }

    [Fact]
    public async Task ScoreOnAnyOtherMoveIsNotAllowed()
    {
        var task = AddTask(TaskStatus.Doing);

        AssertFailed(TaskErrors.ScoreNotAllowed, await _commands.MoveAsync(task.Id, 1, new MoveTaskInput(TaskStatus.Review, null, 3), _user, Now));
        AssertNothingSaved();
    }

    // ----- PromoteTask -----

    [Fact]
    public async Task PromoteWithAReadyRoundMovesToToDoWithItsScore()
    {
        var task = AddTask();
        var round = ReadyRound(task);

        var result = await _commands.PromoteAsync(task.Id, 1, round.Id, _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Equal(8, task.Score!.Value.Value);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
    }

    [Fact]
    public async Task HumanPromotionOfAReadyRoundUnassignsTheTask()
    {
        var task = AddTask();
        TaskTestData.AssertSuccess(task.Assign(Actor.Human(UserId.New()), _user.Actor, Now));
        var round = ReadyRound(task);

        var result = await _commands.PromoteAsync(task.Id, 1, round.Id, _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Null(task.Assignee);
        Assert.Single(task.DomainEvents.OfType<TaskUnassigned>());
    }

    [Fact]
    public async Task PromoteWithAnUnknownRoundIsAMismatch()
    {
        var task = AddTask();

        AssertFailed(TaskErrors.RoundMismatch, await _commands.PromoteAsync(task.Id, 1, RefinementRoundId.New(), _user, Now));
    }

    [Fact]
    public async Task PromoteWithARoundOfAnotherTaskIsAMismatch()
    {
        var task = AddTask();
        var other = AddTask();
        var round = ReadyRound(other);

        AssertFailed(TaskErrors.RoundMismatch, await _commands.PromoteAsync(task.Id, 1, round.Id, _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task PromoteWithAnOpenRoundIsNotReady()
    {
        var task = AddTask();
        var round = RefinementRound.Create(task.Id, 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, Score.Create(5).Value, [], "Rationale.", AgentRunId.New(), TaskTestData.Now).Value;
        _rounds.Items.Add(round);

        AssertFailed(RefinementErrors.NotReady, await _commands.PromoteAsync(task.Id, 1, round.Id, _user, Now));
    }

    [Fact]
    public async Task PromoteAfterTheTaskLeftBacklogIsAnInvalidTransition()
    {
        var task = AddTask(TaskStatus.ToDo);
        var round = ReadyRound(task);

        AssertFailed(TaskErrors.InvalidTransition, await _commands.PromoteAsync(task.Id, 1, round.Id, _user, Now));
    }

    private RefinementRound ReadyRound(TaskItem task)
    {
        var round = RefinementRound.Create(task.Id, 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, Score.Create(8).Value, [], "Rationale.", AgentRunId.New(), TaskTestData.Now).Value;
        TaskTestData.AssertSuccess(round.Evaluate(RefinementOutcome.Ready, round.ProposedScore, "Rationale.", AgentRunId.New(), TaskTestData.Now));
        _rounds.Items.Add(round);
        return round;
    }

    // ----- Block / Unblock -----

    [Fact]
    public async Task BlockFlagsTheTask()
    {
        var task = AddTask();

        var result = await _commands.BlockAsync(task.Id, 1, "Waiting for API", _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Waiting for API", task.Blocked!.Text);
        Assert.True(result.Value.IsBlocked);
        Assert.Equal(2, result.Value.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task BlockNeedsAReason(string? reason)
    {
        var task = AddTask();

        AssertFailed(TaskErrors.BlockReasonRequired, await _commands.BlockAsync(task.Id, 1, reason, _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task BlockingTwiceIsRefused()
    {
        var task = AddTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("a", _user.Actor, TaskTestData.Now));

        AssertFailed(TaskErrors.AlreadyBlocked, await _commands.BlockAsync(task.Id, 1, "b", _user, Now));
    }

    [Fact]
    public async Task BlockingADoneTaskIsClosed()
    {
        var task = AddTask(TaskStatus.Done);

        AssertFailed(TaskErrors.TaskClosed, await _commands.BlockAsync(task.Id, 1, "b", _user, Now));
    }

    [Fact]
    public async Task UnblockClearsTheBlock()
    {
        var task = AddTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("a", _user.Actor, TaskTestData.Now));

        var result = await _commands.UnblockAsync(task.Id, 1, _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Null(task.Blocked);
        Assert.False(result.Value.IsBlocked);
    }

    [Fact]
    public async Task UnblockingAFreeTaskIsRefused()
    {
        var task = AddTask();

        AssertFailed(TaskErrors.NotBlocked, await _commands.UnblockAsync(task.Id, 1, _user, Now));
        AssertNothingSaved();
    }

    // ----- AssignTask -----

    [Fact]
    public async Task AssignSetsTheFirstAssignee()
    {
        var task = AddTask();
        var ada = Actor.Human(UserId.New());

        var result = await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(ada, null, null), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(ada, task.Assignee);
        Assert.Equal(ada.UserId!.Value.Value, result.Value.Task.AssigneeId);
        Assert.Null(result.Value.Run);
        Assert.Empty(task.Reassignments);
    }

    [Fact]
    public async Task AssigneeWithoutProjectAccessIsNotAccessible()
    {
        var task = AddTask();
        _assigneeAccess.Allowed = [];

        var result = await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), null, null), _user, Now);

        AssertFailed(TaskErrors.AssigneeNotAccessible, result);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Null(task.Assignee);
    }

    [Fact]
    public async Task AssigneeWithAccessGrantedIsAccepted()
    {
        var task = AddTask();
        var ada = Actor.Human(UserId.New());
        _assigneeAccess.Allowed = [(_project.Id, ada.UserId!.Value)];

        Assert.True((await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(ada, null, null), _user, Now)).IsSuccess);
    }

    [Fact]
    public async Task AssigningTheSameAssigneeIsRefused()
    {
        var ada = Actor.Human(UserId.New());
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(ada, ada, TaskTestData.Now));

        AssertFailed(TaskErrors.SameAssignee, await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(ada, "note", "feature/x"), _user, Now));
        AssertNothingSaved();
    }

    [Fact]
    public async Task ReassignRecordsTheHandOverWithNoteAndBranch()
    {
        var ada = Actor.Human(UserId.New());
        var grace = Actor.Human(UserId.New());
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(ada, ada, TaskTestData.Now));

        var result = await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(grace, " handing over ", "feature/tp-1"), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(grace, task.Assignee);
        Assert.Equal("feature/tp-1", task.WorkingBranch!.Value);
        var reassignment = Assert.Single(task.Reassignments);
        Assert.Equal("handing over", reassignment.ContextNote);
        Assert.Null(reassignment.Instruction);
        Assert.Equal(_user.Actor, reassignment.By);
        Assert.Equal("feature/tp-1", result.Value.Task.WorkingBranch);
    }

    [Fact]
    public async Task ReassignHumanToHumanWithoutNoteSucceeds()
    {
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(Actor.Human(UserId.New()), Actor.Human(UserId.New()), TaskTestData.Now));

        var result = await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), null, "feature/x"), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Null(Assert.Single(task.Reassignments).ContextNote);
    }

    [Fact]
    public async Task ReassignNeedsAWorkingBranchWhenTheTaskHasNone()
    {
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(Actor.Human(UserId.New()), Actor.Human(UserId.New()), TaskTestData.Now));

        AssertFailed(
            TaskErrors.WorkingBranchRequired,
            await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), "note", null), _user, Now));
    }

    [Fact]
    public async Task ReassignRejectsAnInvalidBranchName()
    {
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(Actor.Human(UserId.New()), Actor.Human(UserId.New()), TaskTestData.Now));

        AssertFailed(
            CommonErrors.BranchNameInvalid,
            await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), "note", "bad branch"), _user, Now));
    }

    [Fact]
    public async Task AssigningADoneTaskIsClosed()
    {
        var task = AddTask(TaskStatus.Done);

        AssertFailed(TaskErrors.TaskClosed, await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), "n", "b"), _user, Now));
    }

    [Fact]
    public async Task AgentAssigneeIsDelegatedToTheAgentAssignmentPort()
    {
        var task = AddTask();
        var input = new AssignTaskInput(Actor.Agent(), "note", "feature/x", "Do it");

        var result = await _commands.AssignAsync(task.Id, 1, input, _user, Now);

        Assert.Same(_agentAssignment.Answer, result);
        var call = Assert.Single(_agentAssignment.Calls);
        Assert.Equal((task.Id, 1L, input), (call.TaskId, call.Version, call.Input));
        Assert.Null(task.Assignee);
        AssertNothingSaved();
    }

    [Fact]
    public async Task HandingBackFromTheAgentIsDelegatedToTheAgentAssignmentPort()
    {
        var task = AddTask(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(Actor.Agent(), Actor.Agent(), TaskTestData.Now));

        await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), "n", "feature/x"), _user, Now);

        Assert.Single(_agentAssignment.Calls);
        AssertNothingSaved();
    }

    [Fact]
    public async Task HumanPathsNeverCallTheAgentAssignmentPort()
    {
        var task = AddTask();

        var result = await _commands.AssignAsync(task.Id, 1, new AssignTaskInput(Actor.Human(UserId.New()), null, null), _user, Now);

        Assert.True(result.IsSuccess);
        Assert.Empty(_agentAssignment.Calls);
    }
}
