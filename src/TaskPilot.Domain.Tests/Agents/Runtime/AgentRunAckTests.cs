using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>The consumer's broker action as a pure result (no test project reaches the Worker, ADR 0116), and the DI method.</summary>
public class AgentRunAckTests
{
    [Theory]
    [InlineData(AgentRunExecutionResult.Finished, AgentRunAckAction.Ack)]
    [InlineData(AgentRunExecutionResult.Ignored, AgentRunAckAction.Ack)]
    [InlineData(AgentRunExecutionResult.HostStopping, AgentRunAckAction.None)]
    [InlineData(AgentRunExecutionResult.DeadLetter, AgentRunAckAction.Reject)]
    [InlineData(AgentRunExecutionResult.UnknownRun, AgentRunAckAction.Reject)]
    public void EveryResultHasItsBrokerAction(AgentRunExecutionResult result, AgentRunAckAction expected)
    {
        Assert.Equal(expected, AgentRunAck.For(result));
    }

    [Fact]
    public void AnUnknownResultIsAProgrammingError()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AgentRunAck.For((AgentRunExecutionResult)99));
    }

    [Fact]
    public void AddAgentRuntimeRegistersTheRuntimeOnce()
    {
        var services = new ServiceCollection();

        services.AddAgentRuntime().AddAgentRuntime();
        services.AddPromptTemplates(typeof(AgentRunAckTests).Assembly).AddPromptTemplates(typeof(AgentRunAckTests).Assembly);

        Assert.Single(services, d => d.ServiceType == typeof(AgentRunExecutor) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Single(services, d => d.ServiceType == typeof(AgentRunSweep) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Single(services, d => d.ServiceType == typeof(IPromptBuilder) && d.ImplementationType == typeof(PromptBuilder));
        Assert.Single(services, d => d.ServiceType == typeof(IPromptTemplateStore) && d.ImplementationType == typeof(EmbeddedPromptTemplateStore));
        Assert.Single(services, d => d.ServiceType == typeof(PromptTemplateAssembly));
    }
}
