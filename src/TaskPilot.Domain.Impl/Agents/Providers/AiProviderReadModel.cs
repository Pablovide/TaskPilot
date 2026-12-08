using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Providers;

/// <summary>The AI provider configuration as the admin sees it: everything except the key (only <see cref="HasApiKey"/>, R10).</summary>
public sealed record AiProviderReadModel(
    ProviderKind Kind,
    string Model,
    string? Endpoint,
    bool HasApiKey,
    int MaxTokensPerRun,
    UserId UpdatedBy,
    DateTimeOffset UpdatedAt,
    CredentialKind? CredentialKind = null,
    decimal? MaxUsdPerCall = null)
{
    public static AiProviderReadModel From(AiProviderConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new AiProviderReadModel(
            config.Kind,
            config.Model,
            // OriginalString: the address exactly as the admin typed it (trimmed). Uri.ToString() would unescape it.
            config.Endpoint?.OriginalString,
            config.ApiKey is not null,
            config.MaxTokensPerRun,
            config.UpdatedBy,
            config.UpdatedAt,
            config.CredentialKind,
            config.MaxUsdPerCall);
    }
}
