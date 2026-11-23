using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Commands;

public class LinkCommandsTests
{
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeOptimisticUnitOfWork _unitOfWork = new();
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly Project _other = Project.Create(
        ProjectName.Create("Beta").Value, ProjectKey.Create("BET").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly CommandUser _user = new(UserId.New(), IsAdmin: false);
    private readonly TaskItem _source;
    private readonly TaskItem _target;
    private readonly LinkCommands _commands;

    public LinkCommandsTests()
    {
        _projects.Items.Add(_project);
        _projects.Items.Add(_other);
        _source = Task(_project, 1);
        _target = Task(_project, 2);
        _commands = new LinkCommands(new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), _unitOfWork), _tasks);
    }

    private TaskItem Task(Project project, int number)
    {
        var task = TaskItem.Create(
            project.Id, TaskNumber.Create(number).Value, $"Task {number}", "d", TaskTestData.Human(), 1m, TaskTestData.Now).Value;
        _tasks.Items.Add(task);
        return task;
    }

    private Task<TaskPilot.Domain.Common.Results.Result<TaskPilot.Domain.Tasks.Queries.TaskLinkReadModel>> Add(
        Guid? target = null, LinkType? type = LinkType.Blocks, Guid? source = null) =>
        _commands.AddAsync(_user, new AddLinkInput(source ?? _source.Id.Value, target ?? _target.Id.Value, type), TaskTestData.Later);

    [Fact]
    public async Task AddReturnsTheLinkWithTheTargetKeyTitleAndStatus()
    {
        var result = await Add();

        Assert.True(result.IsSuccess);
        Assert.Equal(_target.Id.Value, result.Value.TargetTaskId);
        Assert.Equal("ALP-2", result.Value.TargetKey);
        Assert.Equal("Task 2", result.Value.TargetTitle);
        Assert.Equal(_target.Status, result.Value.TargetStatus);
        Assert.Equal(LinkType.Blocks, result.Value.LinkType);
        Assert.Equal(_source.Links.Single().Id.Value, result.Value.Id);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
        Assert.Contains(_source.DomainEvents, e => e is TaskLinkAdded);
    }

    [Fact]
    public async Task TypeDefaultsToRelatesTo()
    {
        var result = await Add(type: null);

        Assert.Equal(LinkType.RelatesTo, result.Value.LinkType);
    }

    [Fact]
    public async Task LinkingChangesNeitherTheStatusNorTheBlockedFlagOfEitherTask()
    {
        var before = (_source.Status, _source.Blocked, _target.Status, _target.Blocked);

        var result = await Add();

        Assert.True(result.IsSuccess);
        Assert.Equal(before, (_source.Status, _source.Blocked, _target.Status, _target.Blocked));
    }

    [Fact]
    public async Task TargetInAnotherProjectIsInvalid()
    {
        var foreign = Task(_other, 1);

        var result = await Add(foreign.Id.Value);

        Assert.Equal(TaskErrors.LinkTargetInvalid, result.Error);
        Assert.Empty(_source.Links);
    }

    [Fact]
    public async Task MissingInvisibleAndForeignTargetsAnswerTheSameError()
    {
        var foreign = Task(_other, 1);
        var missing = await Add(Guid.NewGuid());
        var otherProject = await Add(foreign.Id.Value);
        _access.DeniedProjects.Add(_other.Id);
        var invisible = await Add(foreign.Id.Value);

        Assert.Equal(TaskErrors.LinkTargetInvalid, missing.Error);
        Assert.Equal(missing.Error, otherProject.Error);
        Assert.Equal(missing.Error, invisible.Error);
    }

    [Fact]
    public async Task SelfLinkIsRefused()
    {
        var result = await Add(_source.Id.Value);

        Assert.Equal(TaskErrors.SelfLink, result.Error);
    }

    [Fact]
    public async Task DuplicateIsRefusedButAnotherTypeIsAllowed()
    {
        await Add();

        Assert.Equal(TaskErrors.DuplicateLink, (await Add()).Error);
        Assert.True((await Add(type: LinkType.DependsOn)).IsSuccess);
    }

    [Fact]
    public async Task InaccessibleSourceIs404AndArchivedIs409()
    {
        _access.DeniedProjects.Add(_project.Id);
        Assert.Equal(TaskErrors.NotFound, (await Add()).Error);

        _access.DeniedProjects.Clear();
        TaskTestData.AssertSuccess(_project.Archive());
        Assert.Equal(TaskPilot.Domain.Projects.ProjectErrors.Archived, (await Add()).Error);
    }

    [Fact]
    public async Task ARaceOnTheSourceRowIsRetriedFromAFreshLoad()
    {
        var unitOfWork = new RollbackUnitOfWork
        {
            FailFirstSaves = 1,
            OnDiscard = () => TaskTestData.AssertSuccess(_source.RemoveLink(_source.Links.Single().Id, TaskTestData.Human(), TaskTestData.Now)),
        };
        var commands = new LinkCommands(new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), unitOfWork), _tasks);

        var result = await commands.AddAsync(
            _user, new AddLinkInput(_source.Id.Value, _target.Id.Value, LinkType.Blocks), TaskTestData.Later);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(2, unitOfWork.SaveAttempts);
        Assert.Single(_source.Links);
    }

    private async Task<Guid> Linked()
    {
        var added = await Add();
        return added.Value.Id;
    }

    [Fact]
    public async Task RemoveDeletesTheLinkAndASecondRemoveIs404()
    {
        var linkId = await Linked();
        var first = await _commands.RemoveAsync(
            _user, new RemoveLinkInput(_source.Id.Value, linkId, _unitOfWork.GetLoadedVersion(_source)), TaskTestData.Later);
        var second = await _commands.RemoveAsync(
            _user, new RemoveLinkInput(_source.Id.Value, linkId, _unitOfWork.GetLoadedVersion(_source)), TaskTestData.Later);

        Assert.True(first.IsSuccess);
        Assert.Empty(_source.Links);
        Assert.Equal(TaskErrors.LinkNotFound, second.Error);
    }

    [Fact]
    public async Task RemoveWithAStaleVersionIs412()
    {
        var linkId = await Linked();

        var result = await _commands.RemoveAsync(
            _user, new RemoveLinkInput(_source.Id.Value, linkId, 99), TaskTestData.Later);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
        Assert.Single(_source.Links);
    }

    [Fact]
    public async Task RemoveOnAnInaccessibleTaskIs404()
    {
        var linkId = await Linked();
        _access.DeniedProjects.Add(_project.Id);

        var result = await _commands.RemoveAsync(
            _user, new RemoveLinkInput(_source.Id.Value, linkId, _unitOfWork.GetLoadedVersion(_source)), TaskTestData.Later);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }
}
