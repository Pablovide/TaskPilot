using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Messaging;
using TaskPilot.Infrastructure.Persistence;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>Exercises the command, event handler and post-commit publisher as one move pipeline.</summary>
public sealed class DoneMovePipelineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandlerNeitherSavesNorPublishes()
    {
        var h = new Harness();
        var constructorTypes = typeof(QueueRepositorySyncOnTaskDone).GetConstructors().Single().GetParameters().Select(p => p.ParameterType).ToArray();

        await h.Handler.HandleAsync(new TaskStatusChanged(h.Task.Id, TaskStatus.Review, TaskStatus.Done, h.User.Actor, Now));

        Assert.DoesNotContain(typeof(IOptimisticUnitOfWork), constructorTypes);
        Assert.DoesNotContain(typeof(IRepositorySyncDispatcher), constructorTypes);
        Assert.Equal(0, h.Inner.Attempts);
        Assert.Empty(h.Broker.Messages);
    }

    [Fact]
    public async Task MessageIsPublishedOnlyAfterTheMoveCommits()
    {
        var h = new Harness();
        h.Inner.OnSave = () => h.Dispatch();

        Assert.True((await h.Move()).IsSuccess);

        Assert.Equal(["commit", nameof(SyncRepository)], h.Log);
    }

    [Fact]
    public async Task RolledBackMovePublishesNothing()
    {
        var h = new Harness { Conflicts = 3 };
        h.Inner.OnSave = () => h.Dispatch();

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await h.Move()).Error);

        Assert.Empty(h.Broker.Messages);
        Assert.Equal(3, h.Inner.Attempts);
    }

    [Fact]
    public async Task BrokerFailureDoesNotFailTheDoneMove()
    {
        var h = new Harness();
        h.Inner.OnSave = () => h.Dispatch();
        h.Broker.Fail = true;

        Assert.True((await h.Move()).IsSuccess);
        Assert.Equal(TaskStatus.Done, h.Task.Status);
    }

    [Fact]
    public async Task TwoDoneMovesPublishOneSync()
    {
        var h = new Harness();
        h.Inner.OnSave = () => h.Dispatch();
        Assert.True((await h.Move()).IsSuccess);
        h.AddReviewTask();

        Assert.True((await h.Move()).IsSuccess);

        Assert.Single(h.Broker.Messages);
    }

    [Fact]
    public async Task DoneMoveSurvivesAConcurrentLinkWrite()
    {
        var h = new Harness();
        h.Inner.OnSave = () =>
        {
            h.Dispatch();
            if (h.Inner.Attempts == 1)
            {
                h.Inner.Outcome = Result.Failure(ConcurrencyErrors.PreconditionFailed);
                h.Project.MarkSyncQueued(h.Project.RepositoryLink!.Id, Now.AddSeconds(1));
                h.OtherMessages.Add(new SyncRepository(h.Project.Id, h.Project.RepositoryLink.Id, Now.AddSeconds(1)));
                h.OtherUnit.SaveCheckedAsync().GetAwaiter().GetResult();
            }
        };

        Assert.True((await h.Move()).IsSuccess);

        Assert.Equal(TaskStatus.Done, h.Task.Status);
        Assert.Equal(2, h.Inner.Attempts); // The handler ran again and coalesced the other writer's queued link.
        Assert.Single(h.Broker.Messages);
    }

    [Fact]
    public async Task MoveGivesUpAfterThreeConflicts()
    {
        var h = new Harness { Conflicts = 3 };
        h.Inner.OnSave = () => h.Dispatch();

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await h.Move()).Error);

        Assert.Equal(3, h.Inner.Attempts);
        Assert.Empty(h.Broker.Messages);
        Assert.Equal(TaskStatus.Review, h.Task.Status);
    }

    private sealed class Harness
    {
        private readonly CommandUser _user = new(UserId.New(), false);
        private readonly TaskReadStore _read;
        private readonly TaskWriteGuard _guard;
        private readonly TaskCommands _commands;
        private readonly QueueRepositorySyncOnTaskDone _handler;
        private readonly PostCommitMessages _messages;

        public Harness()
        {
            Project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, false, Now).Value;
            Project.LinkRepository(RepositoryUrl.Create("https://example.test/repo").Value, BranchName.Create("main").Value, null, Role.Admin, []);
            Task = CreateReviewTask();
            Tasks.Items.Add(Task);
            Projects.Items.Add(Project);
            Broker = new Broker(Log);
            _messages = new PostCommitMessages(Broker, Broker, Broker, NullLogger<PostCommitMessages>.Instance);
            _handler = new QueueRepositorySyncOnTaskDone(Projects, Tasks, new Activity(), _messages, new RepositorySyncTiming(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(2)));
            Inner = new Inner(this);
            Unit = new PostCommitUnitOfWork(Inner, _messages);
            OtherMessages = new PostCommitMessages(Broker, Broker, Broker, NullLogger<PostCommitMessages>.Instance);
            OtherUnit = new PostCommitUnitOfWork(new Inner(this) { Outcome = Result.Success() }, OtherMessages);
            _guard = new TaskWriteGuard(new ProjectAccessGuard(Projects, Tasks, new Access()), Unit);
            _read = new TaskReadStore(this);
            _commands = new TaskCommands(_guard, Tasks, Projects, new Rounds(), new Access(), Unit, _read, new Assignment(), new Runs());
        }

        public InMemoryProjectRepository Projects { get; } = new();
        public InMemoryTaskRepository Tasks { get; } = new();
        public Project Project { get; }
        public TaskItem Task { get; private set; }
        public CommandUser User => _user;
        public List<string> Log { get; } = [];
        public Broker Broker { get; }
        public QueueRepositorySyncOnTaskDone Handler => _handler;
        public Inner Inner { get; }
        public PostCommitUnitOfWork Unit { get; }
        public PostCommitMessages OtherMessages { get; }
        public PostCommitUnitOfWork OtherUnit { get; }
        public int Conflicts { get => Inner.Conflicts; init => Inner.Conflicts = value; }

        public void AddReviewTask()
        {
            Task = CreateReviewTask();
            Tasks.Items.Add(Task);
        }

        public void Dispatch() => _handler.HandleAsync(new TaskStatusChanged(Task.Id, TaskStatus.Review, TaskStatus.Done, _user.Actor, Now)).GetAwaiter().GetResult();

        public Task<Result<TaskDetailReadModel>> Move() => _commands.MoveAsync(Task.Id, 1, new MoveTaskInput(TaskStatus.Done, null, null), _user, Now);

        private TaskItem CreateReviewTask()
        {
            var actor = _user.Actor;
            var task = TaskItem.Create(Project.Id, TaskNumber.Create(Tasks.Items.Count + 1).Value, "done", null, actor, 1, Now).Value;
            _ = task.PromoteManually(Score.Create(3).Value, actor, Now);
            _ = task.Assign(actor, actor, Now);
            _ = task.StartDoing(actor, Now);
            _ = task.SendToReview(actor, Now);
            task.ClearDomainEvents();
            return task;
        }
    }

    private sealed class Inner(Harness h) : IOptimisticUnitOfWork
    {
        public Action? OnSave { get; set; }
        public Result Outcome { get; set; } = Result.Success();
        public int Attempts { get; private set; }
        public int Conflicts { get; set; }
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default) where TId : notnull
        {
            Attempts++;
            OnSave?.Invoke();
            if (Conflicts > 0) { Conflicts--; Outcome = Result.Failure(ConcurrencyErrors.PreconditionFailed); }
            if (Outcome.IsSuccess) h.Log.Add("commit");
            else ResetReview();
            return Task.FromResult(Outcome);
        }
        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) { h.Log.Add("commit"); return Task.FromResult(Result.Success()); }
        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate) where TId : notnull => 1;
        public void DiscardChanges() { Outcome = Result.Success(); ResetReview(); }
        private void ResetReview()
        {
            if (h.Task.Status == TaskStatus.Done)
            {
                _ = h.Task.ReturnToToDo(h.User.Actor, Now);
                _ = h.Task.Assign(h.User.Actor, h.User.Actor, Now);
                _ = h.Task.StartDoing(h.User.Actor, Now);
                _ = h.Task.SendToReview(h.User.Actor, Now);
                h.Task.ClearDomainEvents();
            }
        }
    }

    private sealed class Broker(List<string> log) : IRepositorySyncDispatcher, IAgentRunDispatcher, IAgentDeliveryDispatcher
    {
        public List<SyncRepository> Messages { get; } = [];
        public bool Fail { get; set; }
        public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default) { log.Add(nameof(SyncRepository)); Messages.Add(message); return Fail ? Task.FromException(new InvalidOperationException("broker")) : Task.CompletedTask; }
        public Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DispatchAsync(DeliverAgentRun message, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Activity : IActivityEntryRepository
    {
        public Task AddAsync(ActivityEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<ActivityEntry>> GetByTaskAsync(TaskItemId taskItemId, int skip = 0, int take = 50, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ActivityEntry>>([]);
    }

    private sealed class InMemoryTaskRepository : ITaskItemRepository
    {
        public List<TaskItem> Items { get; } = [];
        public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
        public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) { Items.Add(taskItem); return Task.CompletedTask; }
        public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<TaskItem>>(Items.Where(x => x.ProjectId == projectId && (status is null || x.Status == status)).ToList());
        public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) => Task.FromResult<decimal?>(Items.Where(x => x.ProjectId == projectId && x.Status == status).Select(x => (decimal?)x.Position).Max());
        public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(x => x.ProjectId == projectId && x.Number == number));
    }

    private sealed class InMemoryProjectRepository : IProjectRepository
    {
        public List<Project> Items { get; } = [];
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
        public Task AddAsync(Project project, CancellationToken cancellationToken = default) { Items.Add(project); return Task.CompletedTask; }
        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => Task.FromResult(Items.Any(x => x.Key == key));
        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Project>>([]);
        public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Project>>([]);
    }

    private sealed class Access : IProjectAccessService
    {
        public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
    private sealed class Rounds : IRefinementRoundRepository
    {
        public Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default) => Task.FromResult<RefinementRound?>(null);
        public Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(RefinementRound round, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(RefinementRound round, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<int> CountByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<IReadOnlyList<RefinementRound>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RefinementRound>>([]);
        public Task<RefinementRound?> GetLatestOpenByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) => Task.FromResult<RefinementRound?>(null);
    }
    private sealed class Assignment : IAgentAssignment { public Task<Result<AssignTaskResult>> AssignAsync(TaskItemId taskId, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now, CancellationToken cancellationToken = default) => Task.FromResult(Result.Failure<AssignTaskResult>(TaskErrors.AgentRunActive)); }
    private sealed class Runs : IAgentRunRepository
    {
        public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) => Task.FromResult<AgentRun?>(null);
        public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>([]);
        public Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>([]);
        public Task<IReadOnlyList<AgentRun>> GetStaleAsync(DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>([]);
    }
    private sealed class TaskReadStore(Harness h) : ITaskReadStore
    {
        public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<TaskDetailReadModel?>(new TaskDetailReadModel(taskId, h.Project.Id.Value, "Alpha", "ALP", "ALP-1", 1, "done", "Details", h.Task.Status, h.Task.Position, 1, h.Task.Reporter.Kind, h.Task.Reporter.UserId?.Value, "reporter", h.Task.Assignee?.Kind, h.Task.Assignee?.UserId?.Value, null, h.Task.Score?.Value, null, false, null, null, h.Task.ReportedAt, h.Task.UpdatedAt, h.Task.ResolvedAt, [], []));
        public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CommentReadModel?> GetCommentAsync(Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
