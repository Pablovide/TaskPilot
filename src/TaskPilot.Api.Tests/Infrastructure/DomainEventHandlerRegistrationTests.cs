using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Tests.Infrastructure;

public class DomainEventHandlerRegistrationTests
{
    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        // The whole test assembly is scanned: handlers of other test classes are registered too, and need their recorder.
        services.AddSingleton<InProcessDomainEventDispatcherTests.Recorder>();
        services.AddDomainEventHandlers(typeof(DomainEventHandlerRegistrationTests).Assembly);

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static List<Type> Own<TEvent>(IServiceProvider provider)
        where TEvent : IDomainEvent =>
        [.. provider.GetServices<IDomainEventHandler<TEvent>>()
            .Select(h => h.GetType())
            .Where(t => t.DeclaringType == typeof(DomainEventHandlerRegistrationTests))];

    private static TaskUnblocked Unblocked() => new(TaskItemId.New(), Actor.Agent(), DateTimeOffset.UnixEpoch);

    [Fact]
    public void HandlersAreResolvedByTheRuntimeTypeOfTheEventInFullNameOrder()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();

        Assert.Equal([typeof(AFirstHandler), typeof(BSecondHandler), typeof(TwoEventsHandler)], Own<TaskUnblocked>(scope.ServiceProvider));
    }

    [Fact]
    public void AClassImplementingTwoHandlerInterfacesIsRegisteredForBoth()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();

        Assert.Contains(typeof(TwoEventsHandler), Own<TaskUnblocked>(scope.ServiceProvider));
        Assert.Contains(typeof(TwoEventsHandler), Own<TaskBlocked>(scope.ServiceProvider));
    }

    [Fact]
    public void HandlersAreScopedNotSingletons()
    {
        using var provider = Build();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        static IDomainEventHandler<TaskUnblocked> Pick(IServiceProvider p) =>
            p.GetServices<IDomainEventHandler<TaskUnblocked>>().First(h => h is AFirstHandler);

        var a = Pick(first.ServiceProvider);
        var b = Pick(first.ServiceProvider);
        var c = Pick(second.ServiceProvider);

        Assert.Same(a, b);
        Assert.NotSame(a, c);
    }

    [Fact]
    public void AbstractAndOpenGenericTypesAreIgnored()
    {
        var services = new ServiceCollection();

        services.AddDomainEventHandlers(typeof(DomainEventHandlerRegistrationTests).Assembly);

        Assert.DoesNotContain(services, d => d.ImplementationType == typeof(AbstractHandler));
        Assert.DoesNotContain(services, d => d.ImplementationType is { IsGenericTypeDefinition: true });
        Assert.All(services, d => Assert.False(d.ServiceType.ContainsGenericParameters));
    }

    [Fact]
    public void ReturnsTheSameCollectionForChaining()
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddDomainEventHandlers(typeof(DomainEventHandlerRegistrationTests).Assembly));
    }

    [Fact]
    public void ScanningTheAssemblyOfAnotherTypeWithoutHandlersRegistersNothing()
    {
        var services = new ServiceCollection();

        services.AddDomainEventHandlers(typeof(IDomainEventHandler<>).Assembly);

        Assert.Empty(services);
    }

    [Fact]
    public void AddDomainScansDomainImplAndFindsOnlyHandlersOfThatAssembly()
    {
        var services = new ServiceCollection();

        services.AddDomain();

        Assert.All(
            services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>)),
            d => Assert.Equal(typeof(DomainServiceCollectionExtensions).Assembly, d.ImplementationType!.Assembly));
    }

    private sealed class AFirstHandler : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class BSecondHandler : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class TwoEventsHandler : IDomainEventHandler<TaskUnblocked>, IDomainEventHandler<TaskBlocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> HandleAsync(TaskBlocked domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }

    private abstract class AbstractHandler : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class OpenGenericHandler<T> : IDomainEventHandler<TaskUnblocked>
    {
        public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }
}
