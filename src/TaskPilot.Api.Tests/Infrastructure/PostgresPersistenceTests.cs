using Microsoft.EntityFrameworkCore;
using Npgsql;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Repositories.Agents;
using TaskPilot.Infrastructure.Persistence.Repositories.Identity;
using TaskPilot.Infrastructure.Persistence.Repositories.Projects;
using TaskPilot.Infrastructure.Persistence.Repositories.Tasks;
using TaskPilot.Infrastructure.Queries;
using TaskPilot.Infrastructure.Seeding;
using TaskPilot.Infrastructure.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>Skipped unless <c>TASKPILOT_PG_TEST</c> holds a PostgreSQL connection string of a role that may create databases.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "TASKPILOT_PG_TEST";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Set {Variable} to a PostgreSQL connection string to run the live database tests.";
        }
    }
}

/// <summary>
/// ADR 0154 and ADR 0155 against a real PostgreSQL. Each test migrates a database with a random name, fills it with the demo data
/// and drops it afterwards.
/// </summary>
[Trait("Category", "LiveSql")]
public sealed class PostgresPersistenceTests : IAsyncLifetime
{
    private const string AdminEmail = "admin@example.com";

    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] BranchNames = ["main", "Fix", "fix"];

    private DbContextOptions<TaskPilotDbContext>? _options;

    public async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable);
        if (string.IsNullOrWhiteSpace(server))
        {
            return;
        }

        var connection = new NpgsqlConnectionStringBuilder(server)
        {
            Database = "taskpilot_test_" + Guid.NewGuid().ToString("N"),
            Pooling = false,
        }.ConnectionString;
        _options = new DbContextOptionsBuilder<TaskPilotDbContext>()
            .UseNpgsql(connection, o => o.MigrationsHistoryTable(TaskPilotDbContext.MigrationsHistoryTable)).Options;

        await using var db = Open();
        await db.Database.MigrateAsync();
        var unitOfWork = Unit(db);
        var hasher = new FakePasswordHasher();
        await new BootstrapAdminService(new UserRepository(db), unitOfWork, hasher).EnsureAdminAsync(AdminEmail, "pw", Now);
        Assert.Equal(DemoSeedOutcome.Seeded, await Seeder(db).SeedAsync(AdminEmail, "pw"));
    }

    public async Task DisposeAsync()
    {
        if (_options is not null)
        {
            await using var db = Open();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task AStaleExpectedVersionIsPreconditionFailedAndWritesNothing()
    {
        await using var first = Open();
        await using var second = Open();
        var id = await first.Set<TaskItem>().Where(t => t.Status != TaskStatus.Done).Select(t => t.Id).FirstAsync();
        var winner = (await new TaskItemRepository(first).GetByIdAsync(id))!;
        var loser = (await new TaskItemRepository(second).GetByIdAsync(id))!;
        var version = Unit(first).GetLoadedVersion(winner);
        Assert.Equal(version, Unit(second).GetLoadedVersion(loser));
        Assert.True(winner.EditDetails("Winner", null, Actor.Agent(), Now).IsSuccess);
        Assert.True(loser.EditDetails("Loser", null, Actor.Agent(), Now).IsSuccess);

        var won = await Unit(first).SaveChangesAsync(winner, version);
        var lost = await Unit(second).SaveChangesAsync(loser, version);

        Assert.True(won.IsSuccess);
        Assert.Equal(ConcurrencyErrors.PreconditionFailed, lost.Error);
        await using var check = Open();
        Assert.Equal("Winner", (await check.Set<TaskItem>().SingleAsync(t => t.Id == id)).Title);

        // The winner's tracked version moved with its save, so it can write again without a reload.
        var next = Unit(first).GetLoadedVersion(winner);
        Assert.NotEqual(version, next);
        Assert.True(winner.EditDetails("Again", null, Actor.Agent(), Now.AddMinutes(1)).IsSuccess);
        Assert.True((await Unit(first).SaveChangesAsync(winner, next)).IsSuccess);
    }

    [PostgresFact]
    public async Task OfManySimultaneousWritersExactlyOneWins()
    {
        const int Writers = 8;
        TaskItemId id;
        await using (var db = Open())
        {
            id = await db.Set<TaskItem>().Where(t => t.Status != TaskStatus.Done).Select(t => t.Id).FirstAsync();
        }

        using var ready = new Barrier(Writers);
        var results = await Task.WhenAll(Enumerable.Range(0, Writers).Select(writer => Task.Factory.StartNew(async () =>
        {
            await using var db = Open();
            var task = (await new TaskItemRepository(db).GetByIdAsync(id))!;
            var version = Unit(db).GetLoadedVersion(task);
            Assert.True(task.EditDetails($"Writer {writer}", null, Actor.Agent(), Now.AddMinutes(writer)).IsSuccess);
            ready.SignalAndWait(TimeSpan.FromSeconds(30));
            return await Unit(db).SaveChangesAsync(task, version);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap()));

        Assert.Single(results, r => r.IsSuccess);
        Assert.All(results.Where(r => r.IsFailure), r => Assert.Equal(ConcurrencyErrors.PreconditionFailed, r.Error));
    }

    [PostgresFact]
    public async Task ANewCommentMovesTheVersionOfItsTaskAndTheReadModelsShowIt()
    {
        await using var db = Open();
        var seeded = await db.Set<TaskItem>().Select(t => new { t.Id, t.ProjectId }).FirstAsync();
        var task = (await new TaskItemRepository(db).GetByIdAsync(seeded.Id))!;
        var before = Unit(db).GetLoadedVersion(task);

        Assert.True(task.AddComment(Actor.Agent(), "Hello", null, Now).IsSuccess);
        Assert.True((await Unit(db).SaveChangesAsync(task, before)).IsSuccess);

        var after = Unit(db).GetLoadedVersion(task);
        Assert.NotEqual(before, after);
        Assert.True(after > 0);
        await using var read = Open();
        var detail = await new TaskReadStore(read).GetAsync(seeded.Id.Value, Guid.Empty, true, default);
        var board = await new BoardReadStore(read).GetForUserAsync(seeded.ProjectId.Value, Guid.Empty, true, default);
        Assert.Equal(after, detail!.Version);
        Assert.Equal(after, board!.Columns.SelectMany(c => c.Tasks).Single(c => c.Id == seeded.Id.Value).Version);
    }

    [PostgresFact]
    public async Task ADuplicateTaskNumberIsReportedAsALostRace()
    {
        await using var db = Open();
        var existing = await db.Set<TaskItem>().AsNoTracking().FirstAsync();
        db.Add(TaskItem.Create(existing.ProjectId, existing.Number, "Twin", null, Actor.Agent(), 1m, Now).Value);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await Unit(db).SaveCheckedAsync()).Error);
    }

    [PostgresFact]
    public async Task ATeamNameThatDiffersOnlyInCaseIsTaken()
    {
        await using var db = Open();
        var sameName = TeamName.Create("dEMO tEAM").Value;

        Assert.True(await new TeamRepository(db).ExistsByNameAsync(sameName));
        Assert.False(await new TeamRepository(db).ExistsByNameAsync(TeamName.Create("Démo Team").Value));
        Assert.Equal("Demo Team", (await db.Set<Team>().SingleAsync()).Name.Value);

        // The unique index refuses it too, when the check above loses a race.
        db.Add(Team.Create(sameName, nameTaken: false, Now).Value);
        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await Unit(db).SaveCheckedAsync()).Error);
    }

    [PostgresFact]
    public async Task LoginWithAnEmailInAnotherCaseFindsTheUser()
    {
        await using var db = Open();

        Assert.NotNull(await new UserRepository(db).GetByEmailAsync(Email.Create("ADMIN@Example.COM").Value));
    }

    [PostgresFact]
    public async Task ProjectsAreListedAlphabeticallyWhateverTheCase()
    {
        await using var db = Open();
        db.Add(Project.Create(ProjectName.Create("zeta").Value, ProjectKey.Create("ZET").Value, null, false, Now).Value);
        db.Add(Project.Create(ProjectName.Create("Zulu").Value, ProjectKey.Create("ZUL").Value, null, false, Now).Value);
        db.Add(Project.Create(ProjectName.Create("aardvark").Value, ProjectKey.Create("AAR").Value, null, false, Now).Value);
        await db.SaveChangesAsync();

        var names = (await new ProjectReadStore(db).ListForUserAsync(Guid.Empty, Role.Admin, true, default)).Select(p => p.Name).ToList();

        Assert.Equal("aardvark", names[0]);
        Assert.Equal(["zeta", "Zulu"], names[^2..]);
    }

    [PostgresFact]
    public async Task BranchNamesThatDifferOnlyInCaseAreTwoBranchesAndTheirDatesAreStoredInUtc()
    {
        var committed = new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.FromHours(5.5));
        await using var db = Open();
        var project = await db.Set<Project>().Include(p => p.RepositoryLink).FirstAsync();
        project.LinkRepository(
            RepositoryUrl.Create("https://github.com/Org/Repo.git").Value, BranchName.Create("main").Value, null, Role.Admin, []);
        var linkId = project.RepositoryLink!.Id;
        var head = CommitSha.Create(new string('a', CommitSha.Length)).Value;
        project.MarkSyncStarted(linkId, Now);
        project.RecordSyncSucceeded(linkId, head, 1,
            [.. BranchNames.Select(n => new RepositoryBranch(BranchName.Create(n).Value, head, committed))], Now);
        await db.SaveChangesAsync();

        await using var read = Open();
        var link = (await read.Set<Project>().Include(p => p.RepositoryLink).SingleAsync(p => p.Id == project.Id)).RepositoryLink!;
        Assert.Equal(["Fix", "fix", "main"], link.Branches.Select(b => b.Name.Value).Order(StringComparer.Ordinal));
        Assert.All(link.Branches, b => Assert.Equal((committed, TimeSpan.Zero), (b.LastCommitAt, b.LastCommitAt.Offset)));
        Assert.Equal("https://github.com/Org/Repo.git", link.Url.Value.OriginalString);
    }

    [PostgresFact]
    public async Task DoneMoveSurvivesAConcurrentLinkWriteOnPostgres()
    {
        await using var db = Open();
        var actor = Actor.Human((await db.Set<User>().FirstAsync()).Id);
        var project = Project.Create(ProjectName.Create("Concurrent sync").Value, ProjectKey.Create("CSY").Value, null, false, Now).Value;
        project.LinkRepository(RepositoryUrl.Create("https://example.test/concurrent").Value, BranchName.Create("main").Value, null, Role.Admin, []);
        var task = TaskItem.Create(project.Id, TaskNumber.Create(1).Value, "done", null, actor, 1, Now).Value;
        Assert.True(task.PromoteManually(Score.Create(3).Value, actor, Now).IsSuccess);
        Assert.True(task.Assign(actor, actor, Now).IsSuccess);
        Assert.True(task.StartDoing(actor, Now).IsSuccess);
        Assert.True(task.SendToReview(actor, Now).IsSuccess);
        db.Add(project);
        db.Add(task);
        Assert.True((await Unit(db).SaveCheckedAsync()).IsSuccess);
        project.ClearDomainEvents();
        task.ClearDomainEvents();

        var broker = new SyncBroker();
        var messages = new PostCommitMessages(broker, broker, broker, NullLogger<PostCommitMessages>.Instance);
        var tasks = new TaskItemRepository(db);
        var projectRepo = new ConcurrentProjectRepository(new ProjectRepository(db), async () =>
        {
            await using var other = Open();
            var concurrentProject = (await new ProjectRepository(other).GetByIdAsync(project.Id))!;
            concurrentProject.MarkSyncQueued(concurrentProject.RepositoryLink!.Id, Now.AddSeconds(1));
            Assert.True((await Unit(other).SaveCheckedAsync()).IsSuccess);
        });
        var handler = new QueueRepositorySyncOnTaskDone(projectRepo, tasks, new ActivityEntryRepository(db), messages, new RepositorySyncTiming(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(2)));
        var inner = new EfUnitOfWork(db, new OneHandler(handler));
        var unit = new PostCommitUnitOfWork(inner, messages);
        var access = new OpenProjectAccess();
        var guard = new TaskWriteGuard(new ProjectAccessGuard(projectRepo, tasks, access), unit);
        var commands = new TaskCommands(guard, tasks, projectRepo, new RefinementRoundRepository(db), access, unit,
            new TaskReadStore(db), new NoAgentAssignment(), new AgentRunRepository(db));

        var result = await commands.MoveAsync(task.Id, inner.GetLoadedVersion(task), new MoveTaskInput(TaskStatus.Done, null, null),
            new CommandUser(actor.UserId!.Value, true), Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Done, result.Value.Status);
        await using var check = Open();
        var savedProject = await new ProjectRepository(check).GetByIdAsync(project.Id);
        Assert.Equal(SyncStatus.Queued, savedProject!.RepositoryLink!.SyncStatus);
        Assert.Equal(Now.AddSeconds(1), savedProject.RepositoryLink.SyncStateChangedAt);
        Assert.Empty(broker.Messages); // the second attempt found the other writer's Queued link and coalesced
        // The entry of the attempt that was rolled back is gone: one line, and it tells the outcome of the attempt that committed.
        var requested = Assert.Single(await new ActivityEntryRepository(check).GetByTaskAsync(task.Id));
        Assert.Equal((ActivityType.RepositorySyncRequested, "{\"v\":1,\"coalesced\":true}"), (requested.Type, requested.Data));
    }

    [PostgresFact]
    public async Task EntriesOfOneMoveKeepAFixedOrder()
    {
        await using var db = Open();
        var taskId = (await db.Set<TaskItem>().AsNoTracking().FirstAsync()).Id;
        var at = Now.AddYears(1);
        // Ten moves, because entry ids are random: ordering by id alone would pass one pair by chance.
        for (var i = 0; i < 10; i++)
        {
            foreach (var type in new[] { ActivityType.Unassigned, ActivityType.StatusChanged })
            {
                db.Add(ActivityEntry.Create(taskId, Actor.Agent(), type, "{\"v\":1}", null, at.AddMinutes(i)).Value);
            }
        }

        await db.SaveChangesAsync();

        var listed = (await new TaskReadStore(db).ListActivityAsync(taskId.Value, Guid.Empty, true, 0, 20, default))!;
        var expected = Enumerable.Repeat(new[] { ActivityType.Unassigned, ActivityType.StatusChanged }, 10).SelectMany(t => t).ToArray();
        Assert.Equal(expected, listed.Select(e => e.Type));
        Assert.Equal(expected, (await new ActivityEntryRepository(db).GetByTaskAsync(taskId, 0, 20)).Select(e => e.Type));
    }

    [PostgresFact]
    public async Task EveryReadQueryRunsOnPostgres()
    {
        await using var db = Open();
        var admin = (await new UserRepository(db).GetByEmailAsync(Email.Create(AdminEmail).Value))!;
        var team = (await new TeamRepository(db).GetByUserAsync(admin.Id)).Single();
        var projects = new ProjectReadStore(db);
        var users = new UserReadStore(db);
        var teams = new TeamReadStore(db);
        var tasks = new TaskReadStore(db);
        var user = admin.Id.Value;

        var listed = await projects.ListForUserAsync(user, Role.Member, false, default);
        Assert.NotEmpty(listed);
        Assert.Contains(listed, p => p.LastActivityAt is not null || p.CreatedAt.Offset == TimeSpan.Zero);
        var project = listed[0].Id;
        Assert.NotNull(await projects.GetAsync(project, user, Role.Member, default));
        Assert.True(await projects.TeamExistsAsync(team.Id.Value, default));
        Assert.Single(await projects.ListAccessAsync(project, default));
        Assert.Equal(3, (await projects.ListMembersAsync(project, 0, 10, default)).Count);
        Assert.NotEmpty(await new ProjectRepository(db).GetAccessibleToTeamsAsync([team.Id]));
        Assert.NotEmpty(await new ProjectRepository(db).GetAccessibleToUserAsync(admin.Id));
        Assert.True(await new ProjectRepository(db).ExistsByKeyAsync((await db.Set<Project>().FirstAsync()).Key));

        Assert.Equal(3, (await users.ListAsync(Role.Member, true, 0, 10, default)).Count);
        Assert.NotNull(await users.GetAsync(user, default));
        Assert.Single(await users.ListTeamsAsync(user, default));
        Assert.Equal(3, (await new UserRepository(db).GetByTeamAsync(team.Id)).Count);
        Assert.Equal(1, await new UserRepository(db).CountActiveAdminsAsync());
        Assert.Null(await new UserRepository(db).GetByRefreshTokenHashAsync("none"));
        Assert.Single(await teams.ListForUserAsync(user, false, default));
        Assert.NotNull(await teams.GetAsync(team.Id.Value, user, false, default));

        var taskRows = await db.Set<TaskItem>().AsNoTracking().ToListAsync();
        Assert.NotEmpty(taskRows);
        foreach (var task in taskRows)
        {
            var id = task.Id.Value;
            Assert.NotNull(await tasks.GetAsync(id, user, false, default));
            foreach (var comment in (await tasks.ListCommentsAsync(id, user, false, 0, 10, default))!)
            {
                Assert.NotNull(await tasks.GetCommentAsync(id, comment.Id, user, false, default));
            }

            Assert.NotNull(await tasks.ListActivityAsync(id, user, false, 0, 10, default));
            Assert.NotNull(await tasks.ListAttachmentsAsync(id, user, false, default));
            Assert.Null(await tasks.GetAttachmentAsync(id, Guid.NewGuid(), user, false, default));
            await new RefinementRoundRepository(db).GetByTaskAsync(task.Id);
            await new RefinementRoundRepository(db).GetLatestOpenByTaskAsync(task.Id);
            await new AgentRunRepository(db).GetActiveByTaskAsync(task.Id);
            await new AgentRunRepository(db).GetByTaskAsync(task.Id);
        }

        Assert.NotNull(await new TaskItemRepository(db).GetByNumberAsync(taskRows[0].ProjectId, taskRows[0].Number));
        Assert.NotNull(await new TaskItemRepository(db).GetMaxPositionAsync(taskRows[0].ProjectId, taskRows[0].Status));
        Assert.NotEmpty(await new TaskItemRepository(db).GetByProjectAsync(taskRows[0].ProjectId, taskRows[0].Status));
        Assert.Empty(await new AgentRunRepository(db).GetStaleAsync(Now, Now, 10));
        Assert.Equal(DemoSeedOutcome.AlreadySeeded, await Seeder(db).SeedAsync(AdminEmail, "pw"));
    }

    private TaskPilotDbContext Open() => new(_options!);

    private static EfUnitOfWork Unit(TaskPilotDbContext db) => new(db, new NoEvents());

    private static DemoDataSeeder Seeder(TaskPilotDbContext db) => new(
        new UserRepository(db), new TeamRepository(db), new ProjectRepository(db), new TaskItemRepository(db),
        new RefinementRoundRepository(db), new AiProviderConfigRepository(db), Unit(db), new FakePasswordHasher(), new FakeClock(Now));

    private sealed class NoEvents : IDomainEventDispatcher
    {
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class OneHandler(QueueRepositorySyncOnTaskDone handler) : IDomainEventDispatcher
    {
        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            foreach (var e in domainEvents.OfType<TaskStatusChanged>()) await handler.HandleAsync(e, cancellationToken);
        }
    }

    private sealed class SyncBroker : IRepositorySyncDispatcher, IAgentRunDispatcher, IAgentDeliveryDispatcher
    {
        public List<SyncRepository> Messages { get; } = [];
        public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default) { Messages.Add(message); return Task.CompletedTask; }
        public Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DispatchAsync(DeliverAgentRun message, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class OpenProjectAccess : IProjectAccessService
    {
        public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class NoAgentAssignment : IAgentAssignment
    {
        public Task<Result<AssignTaskResult>> AssignAsync(TaskItemId taskId, long expectedVersion, AssignTaskInput input, CommandUser user,
            DateTimeOffset now, CancellationToken cancellationToken = default) => Task.FromResult(Result.Failure<AssignTaskResult>(TaskErrors.AgentRunActive));
    }

    private sealed class ConcurrentProjectRepository(IProjectRepository inner, Func<Task> afterFirstUpdate) : IProjectRepository
    {
        private int _updates;
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);
        public Task AddAsync(Project project, CancellationToken cancellationToken = default) => inner.AddAsync(project, cancellationToken);
        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => inner.ExistsByKeyAsync(key, cancellationToken);
        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => inner.GetAccessibleToTeamsAsync(teamIds, cancellationToken);
        public async Task UpdateAsync(Project project, CancellationToken cancellationToken = default)
        {
            await inner.UpdateAsync(project, cancellationToken);
            if (Interlocked.Increment(ref _updates) == 1) await afterFirstUpdate();
        }
        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) => inner.GetAccessibleToUserAsync(userId, cancellationToken);
    }
}
