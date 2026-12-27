using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Repositories.Agents;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>The delivery table of ADR 0164 against a real PostgreSQL, on a database of its own that is dropped afterwards.</summary>
[Trait("Category", "LiveSql")]
public sealed class PostgresAgentDeliveryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    private static readonly CommitSha Base = CommitSha.Create(new string('a', CommitSha.Length)).Value;

    private static readonly CommitSha Commit = CommitSha.Create(new string('b', CommitSha.Length)).Value;

    private static readonly BranchName Main = BranchName.Create("main").Value;

    private static readonly BranchName Feature = BranchName.Create("Feature/tp-1").Value;

    private DbContextOptions<TaskPilotDbContext>? _options;
    private Project _project = null!;
    private TaskItem _task = null!;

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
        _project = Project.Create(ProjectName.Create("Delivery").Value, ProjectKey.Create("DLV").Value, null, false, Now).Value;
        Assert.True(_project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/repo.git").Value, Main, EncryptedSecret.Create("cipher").Value, Role.Admin, [], true).IsSuccess);
        _task = TaskItem.Create(_project.Id, TaskNumber.Create(1).Value, "Add retry", null, Actor.Agent(), 1m, Now).Value;
        db.Add(_project);
        db.Add(_task);
        await db.SaveChangesAsync();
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
    public async Task ADeliveryRoundTripsThroughPostgres()
    {
        var link = _project.RepositoryLink!.Id;
        var pullRequest = PullRequestReference.Create(12, "https://github.com/org/repo/pull/12", _project.RepositoryLink.Url).Value;
        var delivery = await AddAsync();
        await using (var db = Open())
        {
            var repository = new AgentDeliveryRepository(db);
            var stored = (await repository.GetByIdAsync(delivery.Id))!;
            Assert.Equal((AgentDeliveryStatus.Pending, "DLV-1: Add retry", Base), (stored.Status, stored.CommitSubject.Value, stored.BaseCommit));
            Assert.Null(stored.CommitSha);
            Assert.Null(await repository.GetLatestPushAsync(link, Feature));
            Assert.True(stored.StartAttempt(Now.AddSeconds(1)).IsSuccess);
            Assert.True(stored.RecordCommit(Commit, Now.AddSeconds(2)).IsSuccess);
            Assert.True(stored.MarkPushed(Now.AddSeconds(3)).IsSuccess);
            Assert.True(stored.MarkDelivered(pullRequest, true, Now.AddSeconds(4)).IsSuccess);
            await repository.UpdateAsync(stored);
            await db.SaveChangesAsync();
        }

        var newer = await AddAsync(createdAt: Now.AddMinutes(1));
        await using var read = Open();
        var deliveries = new AgentDeliveryRepository(read);
        var saved = (await deliveries.GetByRunAsync(delivery.AgentRunId))!;
        Assert.Equal((AgentDeliveryStatus.Delivered, Commit, 1, 1), (saved.Status, saved.CommitSha, saved.Attempt, saved.AutomaticAttempts));
        Assert.Equal(_project.RepositoryLink.Url, saved.RepositoryUrl);
        Assert.Equal((12, pullRequest.Url), (saved.PullRequestNumber, saved.PullRequestUrl));
        Assert.Equal((_task.Id, _project.Id, link, Feature, Main), (saved.TaskItemId, saved.ProjectId, saved.RepositoryLinkId, saved.Branch, saved.TargetBranch));
        Assert.Equal(
            (Now, Now.AddSeconds(1), Now.AddSeconds(3), Now.AddSeconds(4)),
            (saved.CreatedAt, saved.AttemptStartedAt, saved.PushedAt, saved.UpdatedAt));

        Assert.Equal(delivery.Id, (await deliveries.GetLatestPushAsync(link, Feature))!.Id);
        Assert.Null(await deliveries.GetLatestPushAsync(link, BranchName.Create("feature/tp-1").Value)); // case-sensitive
        Assert.Null(await deliveries.GetLatestPushAsync(RepositoryLinkId.New(), Feature));
        Assert.Equal(newer.Id, (await deliveries.GetLatestByTaskAsync(_task.Id))!.Id);
        Assert.Equal([newer.Id, delivery.Id], (await deliveries.GetByTaskAsync(_task.Id)).Select(d => d.Id));
        Assert.Equal([newer.Id], (await deliveries.GetStaleAsync(Now.AddHours(1), 10)).Select(d => d.Id));
        Assert.Empty(await deliveries.GetStaleAsync(newer.UpdatedAt, 10));
        Assert.True((await read.Set<Project>().Include(p => p.RepositoryLink).SingleAsync(p => p.Id == _project.Id)).RepositoryLink!.AllowAgentPush);
    }

    [PostgresFact]
    public async Task TheDatabaseRefusesInconsistentDeliveries()
    {
        var id = (await AddAsync()).Id.Value;
        await using var db = Open();
        const string pushed = "\"CommitSha\" = repeat('b', 40), \"PushedAt\" = now()";
        const string pullRequest = "\"PullRequestNumber\" = 1, \"PullRequestUrl\" = 'https://github.com/o/r/pull/1'";

        (string Set, string Constraint)[] refused =
        [
            ("\"Status\" = 5", "CK_AgentDeliveries_Status"),
            ("\"Status\" = 4, \"FailureCode\" = 20", "CK_AgentDeliveries_FailureCode"),
            ("\"Attempt\" = 0", "CK_AgentDeliveries_Attempt"),
            ("\"AutomaticAttempts\" = 0", "CK_AgentDeliveries_AutomaticAttempts"),
            ("\"AutomaticAttempts\" = 4", "CK_AgentDeliveries_AutomaticAttempts"),
            ("\"Status\" = 1, \"PushedAt\" = now()", "CK_AgentDeliveries_PushedCommit"),
            // Pending: no failure and no push.
            ("\"FailureCode\" = 12", "CK_AgentDeliveries_StatusData"),
            (pushed, "CK_AgentDeliveries_StatusData"),
            // Pushed: a push, and only a pull request failure.
            ("\"Status\" = 1", "CK_AgentDeliveries_StatusData"),
            ($"\"Status\" = 1, {pushed}, \"FailureCode\" = 10", "CK_AgentDeliveries_StatusData"),
            ($"\"Status\" = 1, {pushed}, {pullRequest}", "CK_AgentDeliveries_PullRequest"),
            // Delivered: a push, no failure, a whole pull request or none.
            ("\"Status\" = 2", "CK_AgentDeliveries_StatusData"),
            ($"\"Status\" = 2, {pushed}, \"FailureCode\" = 19", "CK_AgentDeliveries_StatusData"),
            ($"\"Status\" = 2, {pushed}, \"PullRequestNumber\" = 1", "CK_AgentDeliveries_PullRequest"),
            ($"\"Status\" = 2, {pushed}, \"PullRequestUrl\" = 'https://github.com/o/r/pull/1'", "CK_AgentDeliveries_PullRequest"),
            ($"\"Status\" = 2, {pushed}, \"PullRequestNumber\" = 0, \"PullRequestUrl\" = 'https://github.com/o/r/pull/0'", "CK_AgentDeliveries_PullRequest"),
            // Conflict and Failed: their own codes, never none.
            ("\"Status\" = 3", "CK_AgentDeliveries_StatusData"),
            ("\"Status\" = 3, \"FailureCode\" = 12", "CK_AgentDeliveries_StatusData"),
            ("\"Status\" = 4", "CK_AgentDeliveries_StatusData"),
            ("\"Status\" = 4, \"FailureCode\" = 0", "CK_AgentDeliveries_StatusData"),
            ("\"Status\" = 4, \"FailureCode\" = 16", "CK_AgentDeliveries_StatusData"),
        ];
        foreach (var (set, constraint) in refused)
        {
            var error = await Record.ExceptionAsync(() => UpdateAsync(set));
            var violation = Assert.IsType<PostgresException>(error);
            Assert.True(
                violation.SqlState == PostgresErrorCodes.CheckViolation && violation.ConstraintName == constraint,
                $"{set}: expected {constraint}, got {violation.SqlState} {violation.ConstraintName}");
        }

        string[] accepted =
        [
            $"\"Status\" = 1, {pushed}",
            "\"Status\" = 1, \"FailureCode\" = 16",
            $"\"Status\" = 2, \"FailureCode\" = NULL, {pullRequest}",
            "\"Status\" = 2, \"PullRequestNumber\" = NULL, \"PullRequestUrl\" = NULL",
            "\"Status\" = 3, \"FailureCode\" = 0",
            "\"Status\" = 4, \"FailureCode\" = 18",
        ];
        foreach (var set in accepted)
        {
            Assert.Equal(1, await UpdateAsync(set));
        }

        // The text is built from the constants above; the id is the only value.
        Task<int> UpdateAsync(string set) =>
            db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                "UPDATE agents.\"AgentDeliveries\" SET " + set + " WHERE \"Id\" = {0}", id));
    }

    [PostgresFact]
    public async Task OneDeliveryPerRun()
    {
        var first = await AddAsync();
        await using var db = Open();
        await new AgentDeliveryRepository(db).AddAsync(Delivery(first.AgentRunId, Now));

        var second = await new EfUnitOfWork(db, new NoEvents()).SaveCheckedAsync();

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, second.Error);
        await using var read = Open();
        Assert.Equal(first.Id, (await read.Set<AgentDelivery>().SingleAsync()).Id);
    }

    private TaskPilotDbContext Open() => new(_options!);

    private AgentDelivery Delivery(AgentRunId run, DateTimeOffset createdAt) => AgentDelivery.Create(
        run, _task.Id, _project.Id, _project.RepositoryLink!.Id, _project.RepositoryLink.Url, Feature, Main, Base, CommitSubject.Create("DLV-1", _task.Title).Value, createdAt).Value;

    /// <summary>Stores a delivery with a cancelled run of its own: the foreign key needs the run, its state does not matter here.</summary>
    private async Task<AgentDelivery> AddAsync(DateTimeOffset? createdAt = null)
    {
        await using var db = Open();
        var run = AgentRun.Queue(_task.Id, AgentRunKind.Pipeline, 1000, RunLimits.Create().Value, Actor.Agent(), Now).Value;
        Assert.True(run.Cancel(Actor.Agent(), Now).IsSuccess);
        db.Add(run);
        var delivery = Delivery(run.Id, createdAt ?? Now);
        await new AgentDeliveryRepository(db).AddAsync(delivery);
        await db.SaveChangesAsync();
        return delivery;
    }

    private sealed class NoEvents : IDomainEventDispatcher
    {
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
