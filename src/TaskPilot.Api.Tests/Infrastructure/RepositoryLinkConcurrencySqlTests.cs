using Microsoft.EntityFrameworkCore;
using Npgsql;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>
/// 3.5b review 1 R1-05 against a real PostgreSQL: a repository link has a version (<c>xmin</c>) of its own, apart from its project's
/// (ADR 0103, ADR 0154). Opt-in like <see cref="PostgresPersistenceTests"/>; each test migrates a database with a random name and
/// drops it afterwards.
/// </summary>
// DECISION (ADR 0156): the test that migrated down to RepositorySync and up again is gone with the migrations it crossed; there is
// only InitialPostgres. What stays here is what PostgresPersistenceTests does not cover: the races on the link, not on a root.
[Trait("Category", "LiveSql")]
public sealed class RepositoryLinkConcurrencySqlTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private DbContextOptions<TaskPilotDbContext>? _options;
    private ProjectId _projectId;
    private RepositoryLinkId _linkId;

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

        var project = Project.Create(
            ProjectName.Create("Race").Value, ProjectKey.Create("RC").Value, null, false, Now).Value;
        project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value, null, Role.Admin, []);
        _projectId = project.Id;
        _linkId = project.RepositoryLink!.Id;

        await using var seed = Open();
        await seed.Database.MigrateAsync();
        seed.Add(project);
        await seed.SaveChangesAsync();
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
    public async Task OfTwoContextsQueuingTheSameLinkOnlyTheFirstSaves()
    {
        await using var first = Open();
        await using var second = Open();
        var winner = await Load(first);
        var loser = await Load(second);
        winner.MarkSyncQueued(_linkId, Now);
        loser.MarkSyncQueued(_linkId, Now.AddSeconds(1));

        var firstSave = await Unit(first).SaveCheckedAsync();
        var secondUnit = Unit(second);
        var secondSave = await secondUnit.SaveCheckedAsync();

        Assert.True(firstSave.IsSuccess);
        Assert.Equal(ConcurrencyErrors.PreconditionFailed, secondSave.Error);
        secondUnit.DiscardChanges();
        var stored = (await Load(second)).RepositoryLink!;
        Assert.Equal(SyncStatus.Queued, stored.SyncStatus);
        Assert.Equal(Now, stored.SyncStateChangedAt);

        // The winner's tracked version moved with its save, so it can write again (the compensation path).
        winner.MarkSyncStarted(_linkId, Now.AddSeconds(2));
        Assert.True((await Unit(first).SaveCheckedAsync()).IsSuccess);
    }

    [PostgresFact]
    public async Task UnlinkingALinkThatChangedMeanwhileIsRefused()
    {
        await using var syncing = Open();
        await using var unlinking = Open();
        var synced = await Load(syncing);
        var stale = await Load(unlinking);
        synced.MarkSyncStarted(_linkId, Now);
        Assert.True((await Unit(syncing).SaveCheckedAsync()).IsSuccess);

        Assert.True(stale.UnlinkRepository(Role.Admin, []).IsSuccess);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await Unit(unlinking).SaveCheckedAsync()).Error);
        await using var check = Open();
        Assert.NotNull((await Load(check)).RepositoryLink);
    }

    [PostgresFact]
    public async Task TheLinkAndItsProjectHaveSeparateVersionsAndDoNotConflict()
    {
        await using var worker = Open();
        await using var admin = Open();
        var syncing = await Load(worker);
        var archiving = await Load(admin);
        var projectVersion = Unit(worker).GetLoadedVersion(syncing);
        var linkVersion = LinkVersion(worker, syncing);

        syncing.MarkSyncQueued(_linkId, Now);
        Assert.True((await Unit(worker).SaveCheckedAsync()).IsSuccess);

        await using (var afterSync = Open())
        {
            var stored = await Load(afterSync);
            Assert.Equal(projectVersion, Unit(afterSync).GetLoadedVersion(stored));
            Assert.NotEqual(linkVersion, LinkVersion(afterSync, stored));
            linkVersion = LinkVersion(afterSync, stored);
        }

        // The project was loaded before the sync write, and its own save still succeeds and leaves the link alone.
        Assert.True(archiving.Archive().IsSuccess);
        Assert.True((await Unit(admin).SaveChangesAsync(archiving, projectVersion)).IsSuccess);

        await using var check = Open();
        var final = await Load(check);
        Assert.True(final.Archived);
        Assert.NotEqual(projectVersion, Unit(check).GetLoadedVersion(final));
        Assert.Equal(linkVersion, LinkVersion(check, final));
        Assert.Equal(SyncStatus.Queued, final.RepositoryLink!.SyncStatus);
    }

    private TaskPilotDbContext Open() => new(_options!);

    private Task<Project> Load(TaskPilotDbContext db) =>
        db.Set<Project>().Include(p => p.RepositoryLink).SingleAsync(p => p.Id == _projectId);

    private static uint LinkVersion(TaskPilotDbContext db, Project project) =>
        db.Entry(project.RepositoryLink!).Property<uint>(AggregateRootConvention.VersionPropertyName).CurrentValue;

    private static EfUnitOfWork Unit(TaskPilotDbContext db) => new(db, new NoEvents());

    private sealed class NoEvents : IDomainEventDispatcher
    {
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
