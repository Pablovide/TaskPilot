using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Handover;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Deliveries;
using TaskPilot.Domain.Tests.Agents.Providers;
using TaskPilot.Domain.Tests.Agents.Runs;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Handover;

/// <summary>
/// One hand-over over in-memory fakes: project ALP with a synced repository, task ALP-1 in ToDo assigned to the caller's colleague
/// Ada, a configured provider (budget 8000), the Minimal profile, the API fakes of 3.6 (unit of work counting saves, dispatcher
/// that refuses to publish before a commit).
/// </summary>
internal sealed class HandoverFixture
{
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public HandoverFixture(TaskStatus status = TaskStatus.ToDo, bool assigned = true)
    {
        Project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, false, Now).Value;
        Projects.Items.Add(Project);
        LinkSyncedRepository();
        Task = TaskItem.Create(Project.Id, TaskNumber.Create(1).Value, "Fix login", "Details", Actor.Human(User.UserId), 1m, Now).Value;
        if (status != TaskStatus.Backlog)
        {
            TaskTestData.AssertSuccess(Task.PromoteToToDo(TaskTestData.Ready(Task.Id), User.Actor, Now));
        }

        if (assigned || status >= TaskStatus.Doing)
        {
            TaskTestData.AssertSuccess(Task.Assign(Ada, Ada, Now));
        }

        if (status >= TaskStatus.Doing)
        {
            TaskTestData.AssertSuccess(Task.StartDoing(Ada, Now));
        }

        if (status >= TaskStatus.Review)
        {
            TaskTestData.AssertSuccess(Task.SendToReview(Ada, Now));
        }

        if (status == TaskStatus.Done)
        {
            TaskTestData.AssertSuccess(Task.Complete(Ada, Now));
        }

        Task.ClearDomainEvents();
        Tasks.Items.Add(Task);
        Providers.Stored = NewProvider();
        Dispatcher = new FakeAgentDispatcher(Uow);
        ReadStore = new TaskModelStore(Tasks);
        Service = new AgentHandoverService(
            new ProjectAccessGuard(Projects, Tasks, Access), Runs, Tasks, Providers, Uow, ReadStore, Dispatcher, Log, Options,
            DeliveryCheck);
    }

    public CommandUser User { get; } = new(UserId.New(), false);

    public Actor Ada { get; } = Actor.Human(UserId.New());

    public Project Project { get; }

    public TaskItem Task { get; }

    public FakeProjectRepository Projects { get; } = new();

    public FakeTaskItemRepository Tasks { get; } = new();

    public FakeProjectAccessService Access { get; } = new();

    public FakeAgentRunRepository Runs { get; } = new();

    public FakeAiProviderRepository Providers { get; } = new();

    public FakeAgentApiUnitOfWork Uow { get; } = new();

    public FakeAgentDispatcher Dispatcher { get; }

    public FakeAgentRunLog Log { get; } = new();

    public TaskModelStore ReadStore { get; }

    public PipelineOptions Options { get; set; } = PipelineOptions.Default;

    public FakeAgentDeliveryRepository Deliveries { get; } = new();

    public NewRunDeliveryCheck DeliveryCheck => new(Deliveries, FakeAgentDeliveryRepository.Timing);

    public AgentHandoverService Service { get; }

    public static AssignTaskInput ToAgent(string? note = "Please implement it", string? branch = "tp-1-fix-login", string? instruction = "Fix the login redirect.") =>
        new(Actor.Agent(), note, branch, instruction);

    public Task<TaskPilot.Domain.Common.Results.Result<AssignTaskResult>> AssignAsync(AssignTaskInput input, long version = 1) =>
        Service.AssignAsync(Task.Id, version, input, User, Now);

    public AgentRun AddActiveRun(AgentRunKind kind = AgentRunKind.Pipeline)
    {
        var run = AgentRun.Queue(Task.Id, kind, 4000, RunLimits.Default, User.Actor, Now).Value;
        Runs.Items.Add(run);
        return run;
    }

    public static AiProviderConfig NewProvider() => AiProviderConfig.Configure(
        ProviderKind.Ollama, "qwen", new Uri("http://localhost:11434"), null, 8000, UserId.New(), Role.Admin, Now).Value;

    public void LinkSyncedRepository()
    {
        LinkRepository();
        Project.MarkSyncQueued(Project.RepositoryLink!.Id, Now);
        CompleteSync();
    }

    /// <summary>Replaces the synced link with a new one that no sync has reached yet.</summary>
    public void RelinkWithoutSync()
    {
        TaskTestData.AssertSuccess(Project.UnlinkRepository(Role.Admin, []));
        LinkRepository();
    }

    private void LinkRepository() =>
        TaskTestData.AssertSuccess(Project.LinkRepository(
            RepositoryUrl.Create("https://github.com/octocat/Hello-World.git").Value, BranchName.Create("main").Value, null, Role.Admin, []));

    /// <summary>Runs the queued sync of the link to success (Syncing, then Succeeded with a head commit).</summary>
    public void CompleteSync()
    {
        var link = Project.RepositoryLink!;
        Project.MarkSyncStarted(link.Id, Now);
        var sha = CommitSha.Create(new string('a', 40)).Value;
        Project.RecordSyncSucceeded(link.Id, sha, 1, [new RepositoryBranch(link.DefaultBranch, sha, Now)], Now);
        Project.ClearDomainEvents();
    }
}

/// <summary>A read store that answers a model of the stored task (enough for the hand-over result).</summary>
internal sealed class TaskModelStore(FakeTaskItemRepository tasks) : ITaskReadStore
{
    public int Reads { get; private set; }

    public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        Reads++;
        var task = tasks.Items.FirstOrDefault(t => t.Id.Value == taskId);
        return Task.FromResult(task is null ? null : new TaskDetailReadModel(
            task.Id.Value, task.ProjectId.Value, "Alpha", "ALP", "ALP-" + task.Number.Value, task.Number.Value, task.Title,
            task.Description, task.Status, task.Position, 2, task.Reporter.Kind, task.Reporter.UserId?.Value, "Reporter",
            task.Assignee?.Kind, task.Assignee?.UserId?.Value, null, task.Score?.Value, task.WorkingBranch?.Value,
            task.Blocked is not null, task.Blocked?.Text, null, task.ReportedAt, task.UpdatedAt, task.ResolvedAt, [], []));
    }

    public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<CommentReadModel?> GetCommentAsync(
        Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
}
