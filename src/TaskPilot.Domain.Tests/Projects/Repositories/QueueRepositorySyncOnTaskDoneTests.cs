using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Projects.Projects;
using TaskPilot.Domain.Tests.Tasks.Activity;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Projects.Repositories;

public sealed class QueueRepositorySyncOnTaskDoneTests
{
    private static readonly DateTimeOffset Now = ProjectBuilder.Now.AddHours(1);
    private static readonly RepositorySyncTiming Timing = new(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(2));
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeActivityEntryRepository _activity = new();
    private readonly Messages _messages = new();

    private (Project Project, TaskItem Task) Setup(bool linked = true)
    {
        var project = linked ? ProjectBuilder.WithLink() : ProjectBuilder.NewProject();
        var task = TaskItem.Create(project.Id, TaskNumber.Create(1).Value, "Done", null,
            Actor.Human(UserId.New()), 1, ProjectBuilder.Now).Value;
        _projects.Items.Add(project);
        _tasks.Items.Add(task);
        return (project, task);
    }

    private QueueRepositorySyncOnTaskDone Sut => new(_projects, _tasks, _activity, _messages, Timing);

    private static TaskStatusChanged Done(TaskItem task) => new(task.Id, TaskStatus.Review, TaskStatus.Done,
        Actor.Human(UserId.New()), Now);

    [Fact]
    public async Task DoneQueuesASyncForALinkedProject()
    {
        var (project, task) = Setup();

        Assert.True((await Sut.HandleAsync(Done(task))).IsSuccess);

        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
        Assert.Same(project, Assert.Single(_projects.Updated));
        Assert.Equal(new SyncRepository(project.Id, project.RepositoryLink.Id, Now), Assert.Single(_messages.Syncs));
        AssertRequested(task, coalesced: false);
    }

    [Fact]
    public async Task DoneWithoutALinkDoesNothing()
    {
        var (project, task) = Setup(linked: false);

        Assert.True((await Sut.HandleAsync(Done(task))).IsSuccess);

        Assert.Empty(_projects.Updated);
        Assert.Empty(_messages.Syncs);
        Assert.Null(project.RepositoryLink);
        Assert.Empty(_activity.Entries);
    }

    [Fact]
    public async Task DoneInAnArchivedProjectDoesNothing()
    {
        var (project, task) = Setup();
        project.Archive();

        Assert.True((await Sut.HandleAsync(Done(task))).IsSuccess);

        Assert.Empty(_projects.Updated);
        Assert.Empty(_messages.Syncs);
        Assert.Empty(_activity.Entries);
    }

    [Fact]
    public async Task LinkWithoutCredentialIsQueued()
    {
        var project = ProjectBuilder.NewProject();
        project.LinkRepository(ProjectBuilder.Url(), ProjectBuilder.Branch(), null, Role.Admin, []);
        var task = AddTask(project);
        _projects.Items.Add(project);
        _tasks.Items.Add(task);

        await Sut.HandleAsync(Done(task));

        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
        Assert.Single(_messages.Syncs);
        AssertRequested(task, coalesced: false);
    }

    [Theory]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    public async Task PendingSyncIsCoalesced(SyncStatus status)
    {
        var (project, task) = Setup();
        var link = project.RepositoryLink!;
        project.MarkSyncQueued(link.Id, Now.AddMinutes(-1));
        if (status == SyncStatus.Syncing) project.MarkSyncStarted(link.Id, Now.AddMinutes(-1));

        await Sut.HandleAsync(Done(task));

        Assert.Empty(_projects.Updated);
        Assert.Empty(_messages.Syncs);
        AssertRequested(task, coalesced: true);
    }

    [Theory]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    public async Task StalePendingSyncIsQueuedAgain(SyncStatus status)
    {
        var (project, task) = Setup();
        var link = project.RepositoryLink!;
        project.MarkSyncQueued(link.Id, Now.AddMinutes(-11));
        if (status == SyncStatus.Syncing) project.MarkSyncStarted(link.Id, Now.AddMinutes(-11));

        await Sut.HandleAsync(Done(task));

        Assert.Equal(SyncStatus.Queued, link.SyncStatus);
        Assert.Single(_projects.Updated);
        Assert.Single(_messages.Syncs);
        AssertRequested(task, coalesced: false);
    }

    [Theory]
    [InlineData("NeverSynced")]
    [InlineData("Succeeded")]
    [InlineData("Failed")]
    public async Task FinishedSyncIsQueuedAgain(string status)
    {
        var (project, task) = Setup();
        var link = project.RepositoryLink!;
        if (status != "NeverSynced")
        {
            project.MarkSyncQueued(link.Id, Now.AddMinutes(-2));
            project.MarkSyncStarted(link.Id, Now.AddMinutes(-2));
            if (status == "Failed") project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, Now.AddMinutes(-1));
            else project.RecordSyncSucceeded(link.Id, CommitSha.Create(new string('a', CommitSha.Length)).Value, 32, [], Now.AddMinutes(-1));
        }

        await Sut.HandleAsync(Done(task));

        Assert.Equal(SyncStatus.Queued, link.SyncStatus);
        Assert.Single(_projects.Updated);
        Assert.Single(_messages.Syncs);
        AssertRequested(task, coalesced: false);
    }

    [Theory]
    [InlineData(TaskStatus.ToDo, TaskStatus.Backlog)]
    [InlineData(TaskStatus.Done, TaskStatus.ToDo)]
    [InlineData(TaskStatus.Done, TaskStatus.Backlog)]
    public async Task OtherTransitionsQueueNothing(TaskStatus from, TaskStatus to)
    {
        var (_, task) = Setup();
        var changed = new TaskStatusChanged(task.Id, from, to, Actor.Human(UserId.New()), Now);

        await Sut.HandleAsync(changed);

        Assert.Empty(_projects.Updated);
        Assert.Empty(_messages.Syncs);
        Assert.Empty(_activity.Entries);
    }

    [Fact]
    public async Task TheEntryBelongsToTheMoveAndItsActor()
    {
        var (_, task) = Setup();
        var done = Done(task);

        await Sut.HandleAsync(done);

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal((done.ChangedBy, done.OccurredAt), (entry.Actor, entry.OccurredAt));
        Assert.Null(entry.TokenUsage);
    }

    private void AssertRequested(TaskItem task, bool coalesced)
    {
        var entry = Assert.Single(_activity.Entries);
        Assert.Equal((task.Id, ActivityType.RepositorySyncRequested), (entry.TaskItemId, entry.Type));
        Assert.Equal(coalesced ? "{\"v\":1,\"coalesced\":true}" : "{\"v\":1,\"coalesced\":false}", entry.Data);
    }

    private static TaskItem AddTask(Project project) => TaskItem.Create(project.Id, TaskNumber.Create(1).Value, "Done", null,
        Actor.Human(UserId.New()), 1, ProjectBuilder.Now).Value;

    private sealed class Messages : IPostCommitMessages
    {
        public List<SyncRepository> Syncs { get; } = [];
        public void Add(SyncRepository message) => Syncs.Add(message);
        public void Add(DeleteRepositoryClone message) { }
        public void Add(RunAgentRun message) { }
        public void Add(DeliverAgentRun message) { }
    }
}
