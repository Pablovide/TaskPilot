using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure;
using TaskPilot.Infrastructure.Messaging;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>ADR 0159 (C4): the messages of in-process handlers leave after the commit, once, and never change its result.</summary>
public sealed class PostCommitUnitOfWorkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    // The three ways to save; each must follow the same rules.
    public static TheoryData<string> Saves => new() { "Plain", "Checked", "Versioned" };

    [Theory]
    [MemberData(nameof(Saves))]
    public async Task MessageIsPublishedOnlyAfterTheCommit(string save)
    {
        var h = new Harness();
        h.Messages.Add(Sync());
        Assert.Empty(h.Log);

        await h.SaveAsync(save);

        Assert.Equal(["commit", nameof(SyncRepository)], h.Log);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public async Task MessageAddedByAHandlerDuringTheSaveIsPublished(string save)
    {
        var h = new Harness();
        var link = RepositoryLinkId.New();
        h.Inner.DuringSave = () =>
        {
            h.Messages.Add(Sync(link));
            h.Messages.Add(new DeleteRepositoryClone(ProjectId.New(), link));
            h.Messages.Add(new RunAgentRun(AgentRunId.New(), 2));
        };

        await h.SaveAsync(save);

        Assert.Equal(["commit", nameof(SyncRepository), nameof(DeleteRepositoryClone), "RunAgentRun 2"], h.Log);
        Assert.Equal(link, Assert.Single(h.Broker.Syncs).LinkId);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public async Task MessageIsPublishedOnlyAfterTheMoveCommits(string save)
    {
        var h = new Harness();
        h.Inner.DuringSave = () => h.Messages.Add(Sync());

        await h.SaveAsync(save);

        Assert.Equal(["commit", nameof(SyncRepository)], h.Log);
    }

    [Theory]
    [InlineData("Checked")]
    [InlineData("Versioned")]
    public async Task RolledBackMovePublishesNothing(string save)
    {
        var h = new Harness();
        h.Inner.DuringSave = () => h.Messages.Add(Sync());
        h.Inner.Outcome = Result.Failure(ConcurrencyErrors.PreconditionFailed);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await h.SaveAsync(save)).Error);

        Assert.Empty(h.Log);
        Assert.Empty(h.Broker.Syncs);
    }

    [Theory]
    [InlineData("Checked")]
    [InlineData("Versioned")]
    public async Task FailedSaveDiscardsMessages(string save)
    {
        var h = new Harness();
        h.Messages.Add(Sync());
        h.Inner.Outcome = Result.Failure(ConcurrencyErrors.PreconditionFailed);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, (await h.SaveAsync(save)).Error);

        h.Inner.Outcome = Result.Success();
        await h.SaveAsync(save);
        Assert.Equal(["commit"], h.Log);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public async Task ThrowingSaveDiscardsMessagesAndRethrows(string save)
    {
        var h = new Harness();
        var boom = new InvalidOperationException("boom");
        h.Messages.Add(Sync());
        h.Inner.DuringSave = () => throw boom;

        Assert.Same(boom, await Assert.ThrowsAsync<InvalidOperationException>(() => h.SaveAsync(save)));

        h.Inner.DuringSave = null;
        await h.SaveAsync(save);
        Assert.Equal(["commit"], h.Log);
    }

    [Fact]
    public async Task DiscardChangesDiscardsMessages()
    {
        var h = new Harness();
        h.Messages.Add(Sync());

        h.Unit.DiscardChanges();

        Assert.Equal(1, h.Inner.Discards);
        await h.Unit.SaveCheckedAsync();
        Assert.Equal(["commit"], h.Log);
    }

    [Fact]
    public async Task MessageIsPublishedOnceAcrossTwoSaves()
    {
        var h = new Harness();
        h.Messages.Add(Sync());

        await h.Unit.SaveChangesAsync();
        await h.Unit.SaveCheckedAsync();

        Assert.Equal(["commit", nameof(SyncRepository), "commit"], h.Log);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public async Task BrokerFailureDoesNotFailTheDoneMove(string save)
    {
        var h = new Harness();
        h.Broker.OnSync = _ => throw new InvalidOperationException("amqp://user:secret@host");
        h.Messages.Add(Sync());
        h.Messages.Add(new RunAgentRun(AgentRunId.New(), 1));

        Assert.True((await h.SaveAsync(save)).IsSuccess);

        // The next message still goes out, and the failed one is not kept for the next save.
        Assert.Equal(["commit", nameof(SyncRepository), "RunAgentRun 1"], h.Log);
        await h.SaveAsync(save);
        Assert.Single(h.Broker.Syncs);
        var (level, text) = Assert.Single(h.Logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains(nameof(SyncRepository), text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HangingPublishIsAbandonedAfterTheLimit()
    {
        var h = new Harness();
        var never = new TaskCompletionSource();
        h.Broker.OnSync = _ => never.Task; // ignores its token
        h.Messages.Add(Sync());
        h.Messages.Add(Sync());
        var watch = Stopwatch.StartNew();

        var result = await h.Unit.SaveCheckedAsync().WaitAsync(TimeSpan.FromSeconds(30));

        // One limit for all messages: the second one is not even tried.
        Assert.True(result.IsSuccess);
        Assert.True(watch.Elapsed >= PostCommitMessages.PublishLimit - TimeSpan.FromMilliseconds(100), watch.Elapsed.ToString());
        Assert.Single(h.Broker.Syncs);
        Assert.Equal(2, h.Logger.Entries.Count);
        Assert.Equal(TimeSpan.FromSeconds(2), PostCommitMessages.PublishLimit);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public async Task PublishIgnoresTheRequestToken(string save)
    {
        using var request = new CancellationTokenSource();
        var h = new Harness();
        CancellationToken seen = default;
        var cancelledAtPublish = true;
        h.Messages.Add(Sync());
        h.Inner.DuringSave = request.Cancel; // the client goes away while the database commits
        h.Broker.OnSync = ct =>
        {
            (seen, cancelledAtPublish) = (ct, ct.IsCancellationRequested);
            return Task.CompletedTask;
        };

        Assert.True((await h.SaveAsync(save, request.Token)).IsSuccess);

        Assert.Single(h.Broker.Syncs);
        Assert.False(cancelledAtPublish);
        Assert.NotEqual(request.Token, seen);
    }

    [Fact]
    public async Task BothUnitOfWorkPortsResolveToTheSameDecorator()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TaskPilot"] = "Host=unused;Database=unused",
            ["Secrets:EncryptionKey"] = Convert.ToBase64String(new byte[32]),
            ["Secrets:KeyId"] = "test-1",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = provider.CreateAsyncScope();
        await using var other = provider.CreateAsyncScope();

        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        Assert.IsType<PostCommitUnitOfWork>(unit);
        Assert.Same(unit, scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>());
        Assert.NotSame(unit, other.ServiceProvider.GetRequiredService<IUnitOfWork>());

        // Handlers add to the collector the decorator publishes from.
        Assert.Same(
            scope.ServiceProvider.GetRequiredService<PostCommitMessages>(),
            scope.ServiceProvider.GetRequiredService<IPostCommitMessages>());
    }

    // ADR 0158 is the first write that sets a stored assignee back to null: change detection must see it. No database.
    [Fact]
    public void AMoveBackIsTrackedAsAnUpdateThatClearsTheAssignee()
    {
        using var context = new TaskPilotDbContext(new DbContextOptionsBuilder<TaskPilotDbContext>()
            .UseNpgsql("Host=unused;Database=unused").Options);
        var human = Actor.Human(UserId.New());
        var task = TaskItem.Create(ProjectId.New(), TaskNumber.Create(1).Value, "Title", null, human, 1m, Now).Value;
        Assert.True(task.PromoteManually(Score.Create(3).Value, human, Now).IsSuccess);
        Assert.True(task.Assign(human, human, Now).IsSuccess);
        context.Attach(task);

        Assert.True(task.ReturnToBacklog(human, Now).IsSuccess);

        var assignee = context.Entry(task).ComplexProperty(t => t.Assignee!);
        context.ChangeTracker.DetectChanges();
        Assert.Null(assignee.CurrentValue);
        Assert.True(assignee.IsModified);
    }

    private static SyncRepository Sync(RepositoryLinkId? link = null) => new(ProjectId.New(), link ?? RepositoryLinkId.New(), Now);

    private sealed class Harness
    {
        public Harness()
        {
            Inner = new InnerUnit(Log);
            Broker = new FakeBroker(Log);
            Messages = new PostCommitMessages(Broker, Broker, Logger);
            Unit = new PostCommitUnitOfWork(Inner, Messages);
        }

        public List<string> Log { get; } = [];

        public InnerUnit Inner { get; }

        public FakeBroker Broker { get; }

        public ListLogger Logger { get; } = new();

        public PostCommitMessages Messages { get; }

        public PostCommitUnitOfWork Unit { get; }

        public async Task<Result> SaveAsync(string save, CancellationToken ct = default)
        {
            switch (save)
            {
                case "Plain":
                    Assert.Equal(7, await Unit.SaveChangesAsync(ct));
                    return Result.Success();
                case "Checked":
                    return await Unit.SaveCheckedAsync(ct);
                default:
                    var task = TaskItem.Create(ProjectId.New(), TaskNumber.Create(1).Value, "t", null, Actor.Agent(), 1m, Now).Value;
                    var result = await Unit.SaveChangesAsync(task, 5, ct);
                    Assert.Equal(5, Inner.ExpectedVersion);
                    return result;
            }
        }
    }

    /// <summary>Stands for EfUnitOfWork: handlers run inside the save, then it commits (or fails).</summary>
    private sealed class InnerUnit(List<string> log) : IOptimisticUnitOfWork
    {
        public Action? DuringSave { get; set; }

        public Result Outcome { get; set; } = Result.Success();

        public int Discards { get; private set; }

        public long ExpectedVersion { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Commit();
            return Task.FromResult(7);
        }

        public Task<Result> SaveChangesAsync<TId>(
            AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
            where TId : notnull
        {
            ExpectedVersion = expectedVersion;
            return Task.FromResult(Commit());
        }

        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) => Task.FromResult(Commit());

        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
            where TId : notnull => 5;

        public void DiscardChanges() => Discards++;

        private Result Commit()
        {
            DuringSave?.Invoke();
            if (Outcome.IsSuccess)
            {
                log.Add("commit");
            }

            return Outcome;
        }
    }

    private sealed class FakeBroker(List<string> log) : IRepositorySyncDispatcher, IAgentRunDispatcher
    {
        public List<SyncRepository> Syncs { get; } = [];

        public Func<CancellationToken, Task> OnSync { get; set; } = _ => Task.CompletedTask;

        public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default)
        {
            log.Add(nameof(SyncRepository));
            Syncs.Add(message);
            return OnSync(cancellationToken);
        }

        public Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default)
        {
            log.Add(nameof(DeleteRepositoryClone));
            return Task.CompletedTask;
        }

        public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default)
        {
            log.Add($"RunAgentRun {attempt}");
            return Task.CompletedTask;
        }
    }

    private sealed class ListLogger : ILogger<PostCommitMessages>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
