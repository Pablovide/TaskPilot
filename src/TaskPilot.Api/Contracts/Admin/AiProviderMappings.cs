using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Api.Contracts.Admin;

public static class AiProviderMappings
{
    public static AiProvider ToAiProvider(this AiProviderReadModel provider) => new()
    {
        Kind = provider.Kind,
        Model = provider.Model,
        Endpoint = provider.Endpoint,
        HasApiKey = provider.HasApiKey,
        MaxTokensPerRun = provider.MaxTokensPerRun,
        CredentialKind = provider.CredentialKind,
        MaxUsdPerCall = provider.MaxUsdPerCall,
        UpdatedBy = provider.UpdatedBy.Value,
        UpdatedAt = provider.UpdatedAt.ToUniversalTime(),
    };

    public static AiProviderTestResult ToAiProviderTestResult(this AiProviderTestOutcome outcome) => new()
    {
        Ok = outcome.Ok,
        Kind = outcome.Kind,
        Model = outcome.Model,
        LatencyMs = outcome.LatencyMs,
        Message = outcome.Message,
    };
}
