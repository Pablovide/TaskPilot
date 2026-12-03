using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Analyst;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

public sealed class AnalystRegistrationTests
{
    [Fact]
    public void AddAnalystAgentRegistersTheHandlerOnceWithDefaults()
    {
        var services = new ServiceCollection();

        services.AddAnalystAgent();
        services.AddAnalystAgent();

        var handler = Assert.Single(services, d => d.ServiceType == typeof(IAgentRunHandler));
        Assert.Equal(typeof(AnalystRunHandler), handler.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, handler.Lifetime);
        Assert.Same(AnalystOptions.Default, Assert.Single(services, d => d.ServiceType == typeof(AnalystOptions)).ImplementationInstance);
        Assert.Equal(typeof(NullAnalystRunDiagnostics), Assert.Single(services, d => d.ServiceType == typeof(IAnalystRunDiagnostics)).ImplementationType);
    }

    [Fact]
    public void BoundOptionsReplaceTheDefaultsAndAreValidated()
    {
        var services = new ServiceCollection();
        var bound = AnalystOptions.Default with { MaxRounds = 4 };

        services.AddAnalystAgent();
        services.AddAnalystAgent(bound);

        Assert.Same(bound, Assert.Single(services, d => d.ServiceType == typeof(AnalystOptions)).ImplementationInstance);
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddAnalystAgent(AnalystOptions.Default with { MaxRounds = 0 }));
    }
}
