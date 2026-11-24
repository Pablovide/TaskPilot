using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Messaging;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Api.Tests.Infrastructure;

public class InProcessDomainEventDispatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static TaskUnblocked Unblocked() => new(TaskItemId.New(), Actor.Agent(), Now);

    private static TaskBlocked Blocked() => new(TaskItemId.New(), "reason", Actor.Agent(), Now);

    private sealed class ListLogger : ILogger<InProcessDomainEventDispatcher>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    internal sealed class Recorder
    {
        public List<string> Calls { get; } = [];
    }

    private sealed class First(Recorder recorder) : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default)
        {
            recorder.Calls.Add("first");
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class Failing(Recorder recorder) : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default)
        {
            recorder.Calls.Add("failing");
            return Task.FromResult(Result.Failure(TaskErrors.NotFound));
        }
    }

    private sealed class Last(Recorder recorder) : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default)
        {
            recorder.Calls.Add("last");
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class ForBlocked(Recorder recorder) : IDomainEventHandler<TaskBlocked>
    {
        public Task<Result> HandleAsync(TaskBlocked domainEvent, CancellationToken cancellationToken = default)
        {
            recorder.Calls.Add("blocked");
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class Throwing : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("boom");
    }

    private sealed class ThrowingStatus : IDomainEventHandler<TaskStatusChanged>
    {
        public Task<Result> HandleAsync(TaskStatusChanged domainEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("boom");
    }

    private static (InProcessDomainEventDispatcher Dispatcher, Recorder Recorder, ListLogger Logger, ServiceProvider Provider) Build(
        Action<IServiceCollection> register)
    {
        var recorder = new Recorder();
        var services = new ServiceCollection();
        services.AddSingleton(recorder);
        register(services);
        var provider = services.BuildServiceProvider();
        var logger = new ListLogger();

        return (new InProcessDomainEventDispatcher(provider, logger), recorder, logger, provider);
    }

    [Fact]
    public async Task HandlersRunInRegistrationOrderForTheRuntimeTypeOfEachEvent()
    {
        var (dispatcher, recorder, _, provider) = Build(s =>
        {
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, First>();
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, Last>();
            s.AddScoped<IDomainEventHandler<TaskBlocked>, ForBlocked>();
        });
        await using var owned = provider;

        // The collection is typed as the interface: dispatch must use the runtime type.
        await dispatcher.DispatchAsync([Blocked(), Unblocked()]);

        Assert.Equal(["blocked", "first", "last"], recorder.Calls);
    }

    [Fact]
    public async Task EventsAreHandledInTheOrderReceived()
    {
        var (dispatcher, recorder, _, provider) = Build(s =>
        {
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, First>();
            s.AddScoped<IDomainEventHandler<TaskBlocked>, ForBlocked>();
        });
        await using var owned = provider;

        await dispatcher.DispatchAsync([Unblocked(), Blocked(), Unblocked()]);

        Assert.Equal(["first", "blocked", "first"], recorder.Calls);
    }

    [Fact]
    public async Task BusinessFailureIsLoggedAtWarningWithoutThePayloadAndTheRestStillRun()
    {
        var (dispatcher, recorder, logger, provider) = Build(s =>
        {
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, First>();
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, Failing>();
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, Last>();
        });
        await using var owned = provider;
        var domainEvent = Unblocked();

        await dispatcher.DispatchAsync([domainEvent]);

        Assert.Equal(["first", "failing", "last"], recorder.Calls);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(nameof(TaskUnblocked), entry.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(Failing), entry.Message, StringComparison.Ordinal);
        Assert.Contains(TaskErrors.NotFound.Code, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(domainEvent.TaskItemId.ToString(), entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExceptionPropagatesAndStopsTheLaterHandlers()
    {
        var (dispatcher, recorder, _, provider) = Build(s =>
        {
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, First>();
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, Throwing>();
            s.AddScoped<IDomainEventHandler<TaskUnblocked>, Last>();
        });
        await using var owned = provider;

        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync([Unblocked()]));

        Assert.Equal(["first"], recorder.Calls);
    }

    [Fact]
    public async Task EventsWithoutHandlersAreIgnored()
    {
        var (dispatcher, recorder, logger, provider) = Build(services => services.AddSingleton(new object()));
        await using var owned = provider;

        await dispatcher.DispatchAsync([Unblocked()]);

        Assert.Empty(recorder.Calls);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task HandlersAreResolvedFromTheScopeOfTheDispatcher()
    {
        var recorder = new Recorder();
        var services = new ServiceCollection();
        services.AddSingleton(recorder);
        services.AddScoped<IDomainEventHandler<TaskUnblocked>, First>();
        await using var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = root.CreateAsyncScope();
        var dispatcher = new InProcessDomainEventDispatcher(scope.ServiceProvider, new ListLogger());

        await dispatcher.DispatchAsync([Unblocked()]);

        Assert.Equal(["first"], recorder.Calls);
    }

    // The unit of work must save nothing when a handler throws. SaveChanges would need a live SQL Server, so the proof is the
    // exception: EfUnitOfWork dispatches before it calls DbContext.SaveChangesAsync, so the throw surfaces from the dispatcher
    // (a save attempt against the fake server would raise a SqlException instead) and the events stay on the aggregate.
    [Fact]
    public async Task AHandlerExceptionAbortsTheUnitOfWorkBeforeAnySaveAndKeepsTheEvents()
    {
        var (dispatcher, _, _, provider) = Build(s => s.AddScoped<IDomainEventHandler<TaskStatusChanged>, ThrowingStatus>());
        await using var owned = provider;
        var options = new DbContextOptionsBuilder<TaskPilotDbContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=none;User Id=x;Password=x;Connect Timeout=1")
            .Options;
        await using var db = new TaskPilotDbContext(options);
        var task = TaskItem.Create(ProjectId.New(), TaskNumber.Create(1).Value, "t", null, Actor.Human(UserId.New()), 1m, Now).Value;
        task.ClearDomainEvents();
        TaskTestStatus.MakeStatusChange(task);
        db.Attach(task);
        var unitOfWork = new EfUnitOfWork(db, dispatcher);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());

        Assert.Single(task.DomainEvents);
    }

    private static class TaskTestStatus
    {
        public static void MakeStatusChange(TaskItem task) =>
            Assert.True(task.PromoteManually(Score.Create(3).Value, Actor.Human(UserId.New()), Now).IsSuccess);
    }
}
