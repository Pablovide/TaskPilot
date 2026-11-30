using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>
/// Skipped unless <c>TASKPILOT_SQL_TEST</c> holds a SQL Server connection string without a database (opt-in, trait
/// <c>LiveSql</c>). The test creates a database with a random name there and drops it afterwards.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveSqlFactAttribute : FactAttribute
{
    public const string Variable = "TASKPILOT_SQL_TEST";

    public LiveSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Set {Variable} to a SQL Server connection string to run the live SQL tests.";
        }
    }
}

/// <summary>3.5b review 1 R1-05 against a real SQL Server: the upgrade of an existing link row and two racing writers.</summary>
[Trait("Category", "LiveSql")]
public sealed class RepositoryLinkConcurrencySqlTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    [LiveSqlFact]
    public async Task OfTwoContextsQueuingTheSameLinkOnlyTheFirstSaves()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(LiveSqlFactAttribute.Variable))
        {
            InitialCatalog = "TaskPilotTest_" + Guid.NewGuid().ToString("N"),
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<TaskPilotDbContext>().UseSqlServer(connection).Options;
        try
        {
            var project = Project.Create(
                ProjectName.Create("Race").Value, ProjectKey.Create("RC").Value, null, false, Now).Value;
            project.LinkRepository(
                RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value, null, Role.Admin, []);
            var linkId = project.RepositoryLink!.Id;
            project.ClearDomainEvents();
            await using (var seed = new TaskPilotDbContext(options))
            {
                await seed.Database.MigrateAsync();
                seed.Add(project);
                await seed.SaveChangesAsync();
                // Back to the schema before this change and up again, so the new columns are added to a table with a row.
                var migrator = seed.GetService<IMigrator>();
                await migrator.MigrateAsync("RepositorySync");
                await migrator.MigrateAsync();
            }

            await using var first = new TaskPilotDbContext(options);
            await using var second = new TaskPilotDbContext(options);
            var winner = await Load(first);
            var loser = await Load(second);
            winner.MarkSyncQueued(linkId, Now);
            loser.MarkSyncQueued(linkId, Now.AddSeconds(1));

            var firstSave = await new EfUnitOfWork(first, new NoEvents()).SaveCheckedAsync();
            var secondUnit = new EfUnitOfWork(second, new NoEvents());
            var secondSave = await secondUnit.SaveCheckedAsync();

            Assert.True(firstSave.IsSuccess);
            Assert.True(secondSave.IsFailure);
            secondUnit.DiscardChanges();
            var stored = (await Load(second)).RepositoryLink!;
            Assert.Equal(SyncStatus.Queued, stored.SyncStatus);
            Assert.Equal(Now, stored.SyncStateChangedAt);

            // The winner's tracked row version moved with its save, so it can write again (the compensation path).
            winner.MarkSyncStarted(linkId, Now.AddSeconds(2));
            Assert.True((await new EfUnitOfWork(first, new NoEvents()).SaveCheckedAsync()).IsSuccess);

            // A delete over a changed row is refused too (Unlink against a concurrent writer).
            await using var third = new TaskPilotDbContext(options);
            var unlinking = await Load(third);
            winner.RecordSyncFailed(linkId, RepositorySyncFailure.TimedOut, Now);
            await first.SaveChangesAsync();
            unlinking.UnlinkRepository(Role.Admin, []);
            Assert.True((await new EfUnitOfWork(third, new NoEvents()).SaveCheckedAsync()).IsFailure);

            Task<Project> Load(TaskPilotDbContext context) =>
                context.Set<Project>().Include(p => p.RepositoryLink).SingleAsync(p => p.Id == project.Id);
        }
        finally
        {
            await using var cleanup = new TaskPilotDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class NoEvents : IDomainEventDispatcher
    {
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
