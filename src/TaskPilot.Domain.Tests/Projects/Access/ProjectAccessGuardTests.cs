using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Projects.Access;

/// <summary>
/// The guard answers from the access port: admin / granted member = yes, member without a grant = no (see the real rule in the
/// Api.Tests truth table). Here the port is a fake, so the tests pin what the guard does with each answer.
/// </summary>
public class ProjectAccessGuardTests
{
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly TaskItem _task;
    private readonly ProjectAccessGuard _guard;

    public ProjectAccessGuardTests()
    {
        _projects.Items.Add(_project);
        _task = TaskItem.Create(
            _project.Id, TaskNumber.Create(1).Value, "Fix login", "Details", TaskTestData.Human(), 1m, TaskTestData.Now).Value;
        _tasks.Items.Add(_task);
        _guard = new ProjectAccessGuard(_projects, _tasks, _access);
    }

    [Fact]
    public async Task AccessibleProjectIsReturned()
    {
        var result = await _guard.GetProjectAsync(_project.Id);

        Assert.True(result.IsSuccess);
        Assert.Same(_project, result.Value);
    }

    [Fact]
    public async Task InaccessibleProjectIsNotFoundNotForbidden()
    {
        _access.DeniedProjects.Add(_project.Id);

        var result = await _guard.GetProjectAsync(_project.Id);

        Assert.Equal(ProjectErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task MissingProjectIsNotFound()
    {
        var result = await _guard.GetProjectAsync(ProjectId.New());

        Assert.Equal(ProjectErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task ProjectAndMissingProjectAnswerIdentically()
    {
        _access.DeniedProjects.Add(_project.Id);

        var denied = await _guard.GetProjectAsync(_project.Id);
        var missing = await _guard.GetProjectAsync(ProjectId.New());

        Assert.Equal(missing.Error, denied.Error);
    }

    [Fact]
    public async Task AccessibleTaskIsReturnedWithItsProject()
    {
        var result = await _guard.GetTaskAsync(_task.Id);

        Assert.True(result.IsSuccess);
        Assert.Same(_task, result.Value.Task);
        Assert.Same(_project, result.Value.Project);
    }

    [Fact]
    public async Task TaskOfAnInaccessibleProjectIsNotFoundWithTheTaskCode()
    {
        _access.DeniedProjects.Add(_project.Id);

        var result = await _guard.GetTaskAsync(_task.Id);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task MissingTaskIsNotFound()
    {
        var result = await _guard.GetTaskAsync(TaskItemId.New());

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task TaskWhoseProjectRowIsMissingIsNotFound()
    {
        _projects.Items.Clear();

        var result = await _guard.GetTaskAsync(_task.Id);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task ArchivedProjectsStayReachableTheArchivedRuleBelongsToTheWriteGuard()
    {
        _project.Archive();

        Assert.True((await _guard.GetProjectAsync(_project.Id)).IsSuccess);
        Assert.True((await _guard.GetTaskAsync(_task.Id)).IsSuccess);
    }

    [Fact]
    public async Task CanAccessAndCanUserAccessDelegateToThePort()
    {
        var other = UserId.New();
        _access.AllowAll = false;
        _access.UserAccess.Add((_project.Id, other));

        Assert.False(await _guard.CanAccessAsync(_project.Id));
        Assert.True(await _guard.CanUserAccessAsync(_project.Id, other));
        Assert.False(await _guard.CanUserAccessAsync(_project.Id, UserId.New()));
    }
}
