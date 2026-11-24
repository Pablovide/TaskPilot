using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>Drops the cached clients when the provider configuration changes (C10). The Worker is another process and reloads on its next run.</summary>
public sealed class AiProviderConfigChangedHandler(LlmClientFactory factory) : IDomainEventHandler<AiProviderConfigChanged>
{
    public Task<Result> HandleAsync(AiProviderConfigChanged domainEvent, CancellationToken cancellationToken = default)
    {
        factory.ClearCache();
        return Task.FromResult(Result.Success());
    }
}
