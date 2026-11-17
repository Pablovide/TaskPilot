using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Commands;

public class TaskWriteGuardTests
{
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeOptimisticUnitOfWork _unitOfWork = new();
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly TaskItem _task;
    private readonly TaskWriteGuard _guard;

    public TaskWriteGuardTests()
    {
        _projects.Items.Add(_project);
        _task = TaskItem.Create(
            _project.Id, TaskNumber.Create(1).Value, "Fix login", "Details", TaskTestData.Human(), 1m, TaskTestData.Now).Value;
        _tasks.Items.Add(_task);
        _guard = new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), _unitOfWork);
    }

    private static Result<int> Ok() => Result.Success(1);

    [Fact]
    public async Task LoadsTheTaskItsProjectAndTheLoadedVersion()
    {
        _unitOfWork.SetVersion(_task, 7);

        var result = await _guard.LoadAsync(_task.Id, expectedVersion: null);

        Assert.True(result.IsSuccess);
        Assert.Same(_task, result.Value.Task);
        Assert.Same(_project, result.Value.Project);
        Assert.Equal(7, result.Value.LoadedVersion);
    }

    [Fact]
    public async Task MatchingExpectedVersionPasses()
    {
        _unitOfWork.SetVersion(_task, 7);

        Assert.True((await _guard.LoadAsync(_task.Id, 7)).IsSuccess);
    }

    [Fact]
    public async Task MissingTaskIsNotFound()
    {
        var result = await _guard.LoadAsync(TaskPilot.Domain.Common.Ids.TaskItemId.New(), 1);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task InaccessibleProjectIsNotFoundNeverForbidden()
    {
        _access.DeniedProjects.Add(_project.Id);

        var result = await _guard.LoadAsync(_task.Id, 1);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task TaskWhoseProjectRowIsMissingIsNotFound()
    {
        _projects.Items.Clear();

        var result = await _guard.LoadAsync(_task.Id, null);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task ArchivedProjectIsAConflict()
    {
        TaskTestData.AssertSuccess(_project.Archive());

        var result = await _guard.LoadAsync(_task.Id, 1);

        Assert.Equal(ProjectErrors.Archived, result.Error);
    }

    [Fact]
    public async Task StaleExpectedVersionIsPreconditionFailed()
    {
        _unitOfWork.SetVersion(_task, 7);

        var result = await _guard.LoadAsync(_task.Id, 6);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
    }

    [Fact]
    public async Task AccessIsCheckedBeforeArchivedAndArchivedBeforeVersion()
    {
        TaskTestData.AssertSuccess(_project.Archive());
        _unitOfWork.SetVersion(_task, 7);

        Assert.Equal(ProjectErrors.Archived, (await _guard.LoadAsync(_task.Id, 6)).Error);

        _access.DeniedProjects.Add(_project.Id);

        Assert.Equal(TaskErrors.NotFound, (await _guard.LoadAsync(_task.Id, 6)).Error);
    }

    [Fact]
    public async Task SaveUsesTheExpectedVersionOfAnIfMatchOperation()
    {
        var guarded = (await _guard.LoadAsync(_task.Id, 1)).Value;

        var result = await _guard.SaveAsync(guarded, 1);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _unitOfWork.LastExpectedVersion);
        Assert.Equal(2, _unitOfWork.GetLoadedVersion(_task));
    }

    [Fact]
    public async Task SaveUsesTheLoadedVersionWhenThereIsNoExpectedVersion()
    {
        _unitOfWork.SetVersion(_task, 4);
        var guarded = (await _guard.LoadAsync(_task.Id, null)).Value;

        var result = await _guard.SaveAsync(guarded, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, _unitOfWork.LastExpectedVersion);
    }

    [Fact]
    public async Task SaveReportsAConcurrentWriterAsPreconditionFailed()
    {
        var guarded = (await _guard.LoadAsync(_task.Id, 1)).Value;
        _unitOfWork.BeforeSave = () => _unitOfWork.SetVersion(_task, 2);

        var result = await _guard.SaveAsync(guarded, 1);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
        Assert.Equal(0, _unitOfWork.SuccessfulSaves);
    }

    [Fact]
    public async Task AppendOnlyRunsOnceWhenTheFirstAttemptSucceeds()
    {
        var attempts = 0;

        var result = await _guard.RunAppendOnlyAsync(_ =>
        {
            attempts++;
            return Task.FromResult(Ok());
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(1, attempts);
        Assert.Equal(0, _unitOfWork.Discards);
    }

    [Fact]
    public async Task AppendOnlyRetriesAfterAConcurrencyFailureOnAFreshUnitOfWork()
    {
        var attempts = 0;

        var result = await _guard.RunAppendOnlyAsync(_ =>
        {
            attempts++;
            return Task.FromResult(attempts < 3 ? Result.Failure<int>(ConcurrencyErrors.PreconditionFailed) : Ok());
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(3, attempts);
        Assert.Equal(2, _unitOfWork.Discards);
    }

    [Fact]
    public async Task AppendOnlyGivesUpAfterThreeAttemptsWithConflict()
    {
        var attempts = 0;

        var result = await _guard.RunAppendOnlyAsync(_ =>
        {
            attempts++;
            return Task.FromResult(Result.Failure<int>(ConcurrencyErrors.PreconditionFailed));
        });

        Assert.Equal(ConcurrencyErrors.Conflict, result.Error);
        Assert.Equal(TaskWriteGuard.MaxAppendOnlyAttempts, attempts);
        Assert.Equal(3, _unitOfWork.Discards);
    }

    [Fact]
    public async Task AppendOnlyDoesNotRetryOtherFailures()
    {
        var attempts = 0;

        var result = await _guard.RunAppendOnlyAsync(_ =>
        {
            attempts++;
            return Task.FromResult(Result.Failure<int>(TaskErrors.NotFound));
        });

        Assert.Equal(TaskErrors.NotFound, result.Error);
        Assert.Equal(1, attempts);
        Assert.Equal(0, _unitOfWork.Discards);
    }

    [Fact]
    public async Task AppendOnlyLoopComposesWithLoadAndSaveAgainstTheFakeUnitOfWork()
    {
        _unitOfWork.FailNextSaves = 2;

        var result = await _guard.RunAppendOnlyAsync<int>(async ct =>
        {
            var guarded = await _guard.LoadAsync(_task.Id, null, ct);
            if (guarded.IsFailure)
            {
                return Result.Failure<int>(guarded.Error);
            }

            var saved = await _guard.SaveAsync(guarded.Value, null, ct);
            return saved.IsFailure ? Result.Failure<int>(saved.Error) : Ok();
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(3, _unitOfWork.SaveAttempts);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
        Assert.Equal(2, _unitOfWork.Discards);
    }
}
