using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>
/// The PostgreSQL model and the unit of work on top of it (ADR 0154, ADR 0155) without a database: the model, the migration script
/// and what is handed to SaveChanges. <see cref="PostgresPersistenceTests"/> proves the same rules against a server.
/// </summary>
public sealed class PostgresModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static TaskPilotDbContext Context(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<TaskPilotDbContext>()
            .UseNpgsql("Host=unused;Database=unused")
            .AddInterceptors(interceptors)
            .Options);

    private static TaskItem NewTask() =>
        TaskItem.Create(ProjectId.New(), TaskNumber.Create(1).Value, "Title", null, Actor.Agent(), 1m, Now).Value;

    [Fact]
    public void EveryAggregateRootAndTheRepositoryLinkUseXminAsTheirVersion()
    {
        using var context = Context();
        var versioned = context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .Where(t => AggregateRootConvention.IsAggregateRoot(t.ClrType) || t.ClrType == typeof(RepositoryLink))
            .ToList();

        Assert.Equal(10, versioned.Count);
        Assert.All(versioned, type =>
        {
            var version = type.FindProperty(AggregateRootConvention.VersionPropertyName)!;
            Assert.Equal(typeof(uint), version.ClrType);
            Assert.True(version.IsConcurrencyToken);
            Assert.Equal(ValueGenerated.OnAddOrUpdate, version.ValueGenerated);
            Assert.Equal("xmin", version.GetColumnName());
        });
    }

    [Fact]
    public void TheMigrationMatchesTheModelAndCreatesNoVersionColumn()
    {
        using var context = Context();

        var script = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);

        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Equal(
            ["InitialPostgres", "ActivityTypeUnassignedAndSyncRequested", "AgentDeliveries"],
            context.Database.GetMigrations().Select(m => m[(m.IndexOf('_', StringComparison.Ordinal) + 1)..]));
        Assert.DoesNotContain("xmin", script, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Version\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMigrationKeepsTheHandWrittenAssigneeForeignKeyAndIndex()
    {
        using var context = Context();

        var script = context.GetService<IMigrator>().GenerateScript();

        Assert.Contains("CREATE INDEX \"IX_TaskItems_AssigneeUserId\" ON tasks.\"TaskItems\" (\"AssigneeUserId\");", script, StringComparison.Ordinal);
        Assert.Contains(
            "ADD CONSTRAINT \"FK_TaskItems_Users_AssigneeUserId\" FOREIGN KEY (\"AssigneeUserId\") REFERENCES identity.\"Users\" (\"Id\")",
            script, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTimestampIsWrittenInUtcWithMillisecondPrecision()
    {
        using var context = Context();
        var timestamps = context.Model.GetEntityTypes().SelectMany(t => t.GetFlattenedProperties())
            .Where(p => (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) == typeof(DateTimeOffset))
            .ToList();
        var local = new DateTimeOffset(2026, 7, 1, 12, 30, 0, TimeSpan.FromHours(2));

        Assert.NotEmpty(timestamps);
        Assert.All(timestamps, property =>
        {
            Assert.Equal("timestamp(3) with time zone", property.GetColumnType());
            var written = (DateTimeOffset)property.GetTypeMapping().Converter!.ConvertToProvider(local)!;
            Assert.Equal(TimeSpan.Zero, written.Offset);
            Assert.Equal(local, written);
        });
    }

    [Fact]
    public void TeamNamesAreUniqueUnderACaseInsensitiveCollation()
    {
        using var context = Context();

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("CREATE COLLATION case_insensitive (LOCALE = 'und-u-ks-level2'", script, StringComparison.Ordinal);
        Assert.Contains("DETERMINISTIC = False", script, StringComparison.Ordinal);
        Assert.Contains("\"Name\" character varying(100) COLLATE case_insensitive NOT NULL", script, StringComparison.Ordinal);
        Assert.True(context.Model.FindEntityType(typeof(Team))!.GetIndexes().Single().IsUnique);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(uint.MaxValue)]
    public void TheLoadedVersionIsTheXminValueAsAPositiveNumber(uint xmin)
    {
        using var context = Context();
        var task = NewTask();
        context.Attach(task).Property<uint>("Version").OriginalValue = xmin;

        Assert.Equal((long)xmin, new EfUnitOfWork(context, new NoEvents()).GetLoadedVersion(task));
    }

    [Fact]
    public async Task TheExpectedVersionIsWhatTheUpdateComparesAndAMismatchIsPreconditionFailed()
    {
        var save = new FailingSave(() => new DbUpdateConcurrencyException());
        await using var context = Context(save);
        var task = NewTask();
        context.Attach(task).Property<uint>("Version").OriginalValue = 7;
        Assert.True(task.AddComment(Actor.Agent(), "Hello", null, Now.AddMinutes(1)).IsSuccess);

        var result = await new EfUnitOfWork(context, new NoEvents()).SaveChangesAsync(task, uint.MaxValue);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
        Assert.Equal(uint.MaxValue, save.Saved!.Entry(task).Property<uint>("Version").OriginalValue);
        // A new child alone would not touch the parent row: the root is updated too, so its xmin moves.
        Assert.Equal(EntityState.Modified, save.Saved.Entry(task).State);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(uint.MaxValue + 1L)]
    public async Task AnExpectedVersionOutsideXminThrowsInsteadOfWrapping(long expected)
    {
        await using var context = Context();
        var task = NewTask();
        context.Attach(task);

        await Assert.ThrowsAsync<OverflowException>(
            () => new EfUnitOfWork(context, new NoEvents()).SaveChangesAsync(task, expected));
    }

    [Fact]
    public async Task AUniqueViolationIsPreconditionFailed()
    {
        await using var context = Context(new FailingSave(() => Failure(PostgresErrorCodes.UniqueViolation)));
        context.Add(NewTask());

        var result = await new EfUnitOfWork(context, new NoEvents()).SaveCheckedAsync();

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
    }

    [Fact]
    public async Task AnotherDatabaseErrorIsNotTranslated()
    {
        await using var context = Context(new FailingSave(() => Failure(PostgresErrorCodes.ForeignKeyViolation)));
        context.Add(NewTask());

        await Assert.ThrowsAsync<DbUpdateException>(() => new EfUnitOfWork(context, new NoEvents()).SaveCheckedAsync());
    }

    private static DbUpdateException Failure(string sqlState) =>
        new("save failed", new PostgresException("failed", "ERROR", "ERROR", sqlState));

    private sealed class FailingSave(Func<Exception> failure) : SaveChangesInterceptor
    {
        public DbContext? Saved { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Saved = eventData.Context;
            throw failure();
        }
    }

    private sealed class NoEvents : IDomainEventDispatcher
    {
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
