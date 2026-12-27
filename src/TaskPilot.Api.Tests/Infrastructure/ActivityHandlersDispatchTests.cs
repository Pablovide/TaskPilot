using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Domain;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Messaging;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>
/// AddDomain (assembly scan) + the real in-process dispatcher + in-memory repositories, no SQL: events raised by a real
/// aggregate come out as activity entries, in order, with the event time (A2/A4).
/// </summary>
public class ActivityHandlersDispatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private sealed class MemoryActivity : IActivityEntryRepository
    {
        public List<ActivityEntry> Entries { get; } = [];

        public Task AddAsync(ActivityEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ActivityEntry>> GetByTaskAsync(
            TaskItemId taskItemId, int skip = 0, int take = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ActivityEntry>>(Entries);
    }

    private sealed class MemoryTasks(List<TaskItem> items) : ITaskItemRepository
    {
        public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(items.FirstOrDefault(t => t.Id == id));

        public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(
            ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class MemoryProjects(Project project) : IProjectRepository
    {
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
            Task.FromResult<Project?>(project.Id == id ? project : null);

        public Task AddAsync(Project value, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
            IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(Project value, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class NoUsers : IUserRepository
    {
        public Task<User?> GetByIdAsync(UserId id, CancellationToken cancellationToken = default) => Task.FromResult<User?>(null);

        public Task AddAsync(User user, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<User?> GetByEmailAsync(Email email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ExistsByEmailAsync(Email email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(User user, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<User>> GetByTeamAsync(TeamId teamId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class NoPostCommitMessages : IPostCommitMessages
    {
        public void Add(SyncRepository message) { }

        public void Add(DeleteRepositoryClone message) { }

        public void Add(RunAgentRun message) { }

        public void Add(DeliverAgentRun message) { }
    }

    private static (ServiceProvider Provider, MemoryActivity Activity, Project Project, List<TaskItem> Tasks) Build()
    {
        var project = Project.Create(ProjectName.Create("TaskPilot").Value, ProjectKey.Create("TP").Value, "d", false, Now).Value;
        var tasks = new List<TaskItem>();
        var activity = new MemoryActivity();
        var services = new ServiceCollection();
        services.AddDomain();
        services.AddSingleton(activity);
        services.AddScoped<IActivityEntryRepository>(sp => sp.GetRequiredService<MemoryActivity>());
        services.AddScoped<ITaskItemRepository>(_ => new MemoryTasks(tasks));
        services.AddScoped<IProjectRepository>(_ => new MemoryProjects(project));
        services.AddScoped<IPostCommitMessages, NoPostCommitMessages>();
        services.AddSingleton(new RepositorySyncTiming(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(2)));
        services.AddScoped<IUserRepository, NoUsers>();
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<InProcessDomainEventDispatcher>>(NullLogger<InProcessDomainEventDispatcher>.Instance);
        services.AddScoped<IDomainEventDispatcher, InProcessDomainEventDispatcher>();

        return (services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }), activity, project, tasks);
    }

    private static string[] Names(string data) => [.. JsonElement.Parse(data).EnumerateObject().Select(p => p.Name)];

    [Fact]
    public async Task TaskCreatedAndStatusChangedBecomeTwoEntriesInOrder()
    {
        var (provider, activity, project, tasks) = Build();
        await using var owned = provider;
        var reporter = Actor.Human(UserId.New());
        var task = TaskItem.Create(project.Id, TaskNumber.Create(9).Value, "Title", "Description", reporter, 1m, Now).Value;
        tasks.Add(task);
        var moved = new TaskStatusChanged(task.Id, TaskStatus.Backlog, TaskStatus.ToDo, reporter, Now.AddMinutes(1), Score.Create(3).Value);
        IReadOnlyCollection<IDomainEvent> events = [.. task.DomainEvents, moved];

        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>().DispatchAsync(events);

        Assert.Equal([ActivityType.TaskCreated, ActivityType.StatusChanged], activity.Entries.Select(e => e.Type));
        Assert.Equal([Now, Now.AddMinutes(1)], activity.Entries.Select(e => e.OccurredAt));
        Assert.All(activity.Entries, e => Assert.Equal(reporter, e.Actor));
        Assert.Equal("{\"v\":1,\"key\":\"TP-9\"}", activity.Entries[0].Data);
        Assert.Equal("{\"v\":1,\"from\":\"Backlog\",\"to\":\"ToDo\",\"score\":3}", activity.Entries[1].Data);
    }

    [Fact]
    public async Task AMoveBackWritesTheStatusChangeAndThenTheUnassignment()
    {
        var (provider, activity, project, tasks) = Build();
        await using var owned = provider;
        var human = Actor.Human(UserId.New());
        var task = TaskItem.Create(project.Id, TaskNumber.Create(1).Value, "Title", "Description", human, 1m, Now).Value;
        tasks.Add(task);
        Assert.True(task.Assign(human, human, Now).IsSuccess);
        task.ClearDomainEvents();
        Assert.True(task.PromoteManually(Score.Create(3).Value, human, Now).IsSuccess);

        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>().DispatchAsync(task.DomainEvents);

        Assert.Equal([ActivityType.StatusChanged, ActivityType.Unassigned], activity.Entries.Select(e => e.Type));
        Assert.Equal(["v", "from", "reason"], Names(activity.Entries[1].Data));
    }

    [Fact]
    public async Task EventsRaisedByTheAggregateAreAllWrittenInOrder()
    {
        var (provider, activity, project, tasks) = Build();
        await using var owned = provider;
        var human = Actor.Human(UserId.New());
        var task = TaskItem.Create(project.Id, TaskNumber.Create(1).Value, "Title", "Description", human, 1m, Now).Value;
        tasks.Add(task);
        Assert.True(task.Assign(human, human, Now.AddMinutes(1)).IsSuccess);
        var comment = task.AddComment(human, "private words", null, Now.AddMinutes(2)).Value;
        Assert.True(task.EditDetails("New title", null, human, Now.AddMinutes(3)).IsSuccess);

        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>().DispatchAsync(task.DomainEvents);

        Assert.Equal(
            [ActivityType.TaskCreated, ActivityType.Assigned, ActivityType.CommentAdded, ActivityType.DetailsEdited],
            activity.Entries.Select(e => e.Type));
        Assert.Equal(["v", "commentId"], Names(activity.Entries[2].Data));
        Assert.Equal(comment.Id.Value.ToString("D"), JsonElement.Parse(activity.Entries[2].Data).GetProperty("commentId").GetString());
        Assert.DoesNotContain("private words", string.Concat(activity.Entries.Select(e => e.Data)), StringComparison.Ordinal);
        Assert.DoesNotContain("New title", string.Concat(activity.Entries.Select(e => e.Data)), StringComparison.Ordinal);
    }
}
