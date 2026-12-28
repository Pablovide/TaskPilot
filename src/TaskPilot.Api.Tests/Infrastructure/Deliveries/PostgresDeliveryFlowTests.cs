using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Queries;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure.Deliveries;

/// <summary>What only a real PostgreSQL shows: the flow over EF Core with its concurrency tokens, and the queries of the board.</summary>
[Trait("Category", "LiveSql")]
public sealed class PostgresDeliveryFlowTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly CommandCounter _commands = new();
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
        _options = new DbContextOptionsBuilder<TaskPilotDbContext>().AddInterceptors(_commands)
            .UseNpgsql(connection, o => o.MigrationsHistoryTable(TaskPilotDbContext.MigrationsHistoryTable)).Options;
        await using var db = Open();
        await db.Database.MigrateAsync();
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
    public async Task TheFlowRunsOnPostgresThroughACrash()
    {
        await using var h = new DeliveryHarness(database: _options);
        var run = h.NewRun();
        await StoreAsync(h.Person, h.Project, h.Task, run);
        h.Host.CrashAt = CrashPoint.AfterThePush;

        await h.EndRunAsync(run, r => r.Succeed(h.NewProposal(), h.Now));
        await h.RunQueueAsync();

        await using var db = Open();
        var delivery = await db.Set<AgentDelivery>().SingleAsync();
        Assert.Equal((AgentDeliveryStatus.Delivered, 2, 12), (delivery.Status, delivery.Attempt, delivery.PullRequestNumber));
        Assert.Equal(delivery.CommitSha, Assert.Single(h.Host.Branches[DeliveryHarness.Branch]));
        Assert.Equal(TaskStatus.Review, (await db.Set<TaskItem>().SingleAsync()).Status);
        Assert.Equal(SyncStatus.Queued, (await db.Set<Project>().Include(p => p.RepositoryLink).SingleAsync()).RepositoryLink!.SyncStatus);
        Assert.Single(h.Syncs);
        Assert.Equal(1, await db.Set<ActivityEntry>().CountAsync(e => e.Type == ActivityType.AgentChangesDelivered));
    }

    [PostgresFact]
    public async Task ALostProjectRaceOnPostgresIsRetried()
    {
        await using var h = new DeliveryHarness(database: _options);
        var run = h.NewRun();
        await StoreAsync(h.Person, h.Project, h.Task, run);
        await h.EndRunAsync(run, r => r.Succeed(h.NewProposal(), h.Now));
        h.Host.DuringPush = _ =>
        {
            // Between the load of the project for Pushed and its save.
            _commands.BeforeNextUpdate = async () =>
            {
                await using var other = Open();
                var project = await other.Set<Project>().Include(p => p.RepositoryLink).SingleAsync();
                project.RecordSyncFailed(project.RepositoryLink!.Id, RepositorySyncFailure.NetworkError, h.Tick());
                await other.SaveChangesAsync();
            };
            return Task.CompletedTask;
        };

        await h.RunQueueAsync();

        Assert.Null(_commands.BeforeNextUpdate);
        await using var db = Open();
        var delivery = await db.Set<AgentDelivery>().SingleAsync();
        Assert.Equal((AgentDeliveryStatus.Delivered, 1), (delivery.Status, delivery.Attempt));
        Assert.Single(h.Syncs);
        Assert.Equal(1, h.Host.CommitsOn(DeliveryHarness.Branch));
    }

    [PostgresFact]
    public async Task AChangeWhileThePushWaitsStopsItOnPostgres()
    {
        await using var h = new DeliveryHarness(database: _options);
        var run = h.NewRun();
        await StoreAsync(h.Person, h.Project, h.Task, run);
        await h.EndRunAsync(run, r => r.Succeed(h.NewProposal(), h.Now));
        var branch = BranchName.Create(DeliveryHarness.Branch).Value;
        h.Host.WhileThePushWaits = () =>
        {
            // The context of the attempt tracks the project from before this sync.
            using var other = Open();
            var project = other.Set<Project>().Include(p => p.RepositoryLink).Single();
            var link = project.RepositoryLink!;
            project.MarkSyncStarted(link.Id, h.Tick());
            project.RecordSyncSucceeded(link.Id, link.HeadCommit!, 1, [], h.Tick(), branch);
            other.SaveChanges();
        };

        await h.RunQueueAsync();

        await using var db = Open();
        var delivery = await db.Set<AgentDelivery>().SingleAsync();
        Assert.Equal((AgentDeliveryStatus.Failed, AgentDeliveryFailure.DefaultBranchRefused), (delivery.Status, delivery.FailureCode));
        Assert.Equal(0, h.Host.CommitsOn(DeliveryHarness.Branch));
        Assert.Equal(branch, (await db.Set<Project>().Include(p => p.RepositoryLink).SingleAsync()).RepositoryLink!.RemoteDefaultBranch);
    }

    [PostgresFact]
    public async Task TheBoardQueryCountDoesNotGrowWithCards()
    {
        var project = Project.Create(ProjectName.Create("Board").Value, ProjectKey.Create("BRD").Value, null, false, Now).Value;
        DeliveryHarness.Ok(project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value,
            EncryptedSecret.Create("cipher").Value, Role.Admin, [], allowAgentPush: true));
        await StoreAsync(project);
        await AddCardAsync(1);

        var (one, few) = await ReadBoardAsync();
        for (var number = 2; number <= 25; number++)
        {
            await AddCardAsync(number);
        }

        var (many, lots) = await ReadBoardAsync();

        Assert.Equal((1, 25), (one.Count, many.Count));
        Assert.Equal(few, lots);
        // The newest delivery of each task, not the older one that failed.
        Assert.All(many, c => Assert.Equal(
            ("Delivered", c.Number, new Uri($"https://github.com/org/repo/pull/{c.Number}")),
            (c.Delivery!.Status, c.Delivery.PullRequestNumber!.Value, c.Delivery.PullRequestUrl)));

        async Task AddCardAsync(int number)
        {
            var task = TaskItem.Create(project.Id, TaskNumber.Create(number).Value, "Card", null, Actor.Agent(), number, Now).Value;
            var (oldRun, newRun) = (CancelledRun(task), CancelledRun(task));
            var old = NewDelivery(task, oldRun, Now);
            DeliveryHarness.Ok(old.Fail(AgentDeliveryFailure.NetworkError, Now));
            var last = NewDelivery(task, newRun, Now.AddMinutes(1));
            DeliveryHarness.Ok(last.RecordCommit(CommitSha.Create(new string('b', 40)).Value, Now));
            DeliveryHarness.Ok(last.MarkPushed(Now));
            DeliveryHarness.Ok(last.MarkDelivered(
                PullRequestReference.Create(number, $"https://github.com/org/repo/pull/{number}", project.RepositoryLink!.Url).Value, true, Now));
            await StoreAsync(task, oldRun, newRun, old, last);
        }

        AgentDelivery NewDelivery(TaskItem task, AgentRun run, DateTimeOffset at) => AgentDelivery.Create(
            run.Id, task.Id, project.Id, project.RepositoryLink!.Id, project.RepositoryLink.Url, BranchName.Create("work").Value, BranchName.Create("main").Value,
            CommitSha.Create(new string('a', 40)).Value, CommitSubject.Create("BRD-1", "Card").Value, at).Value;

        async Task<(IReadOnlyList<Domain.Tasks.Queries.TaskCardReadModel> Cards, int Commands)> ReadBoardAsync()
        {
            await using var db = Open();
            _commands.Count = 0;
            var board = await new BoardReadStore(db).GetForUserAsync(project.Id.Value, Guid.NewGuid(), isAdmin: true, CancellationToken.None);
            return ([.. board!.Columns.SelectMany(c => c.Tasks)], _commands.Count);
        }
    }

    private static AgentRun CancelledRun(TaskItem task)
    {
        var run = AgentRun.Queue(task.Id, AgentRunKind.Pipeline, 1000, RunLimits.Default, Actor.Agent(), Now).Value;
        DeliveryHarness.Ok(run.Cancel(Actor.Agent(), Now));
        return run;
    }

    private TaskPilotDbContext Open() => new(_options!);

    private async Task StoreAsync(params object[] rows)
    {
        await using var db = Open();
        db.AddRange(rows);
        await db.SaveChangesAsync();
    }

    /// <summary>Counts the commands, and lets another writer in right before the next update.</summary>
    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; set; }

        public Func<Task>? BeforeNextUpdate { get; set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            Count++;
            if (BeforeNextUpdate is { } before && command.CommandText.Contains("UPDATE ", StringComparison.Ordinal))
            {
                BeforeNextUpdate = null;
                await before();
            }

            return result;
        }
    }
}
