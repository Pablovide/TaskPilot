using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Providers;

/// <summary>GetAiProvider (task 3.5a O8). Administrator only is enforced by the API policy; the read model never carries the key.</summary>
public sealed class AiProviderQueries(IAiProviderConfigRepository repository)
{
    public async Task<Result<AiProviderReadModel>> GetAsync(CancellationToken cancellationToken = default)
    {
        var config = await repository.GetAsync(cancellationToken);
        return config is null
            ? Result.Failure<AiProviderReadModel>(AgentErrors.ProviderNotConfigured)
            : Result.Success(AiProviderReadModel.From(config));
    }
}
