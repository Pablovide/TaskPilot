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
    DateTimeOffset UpdatedAt)
{
    public static AiProviderReadModel From(AiProviderConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new AiProviderReadModel(
            config.Kind,
            config.Model,
            FormatEndpoint(config.Endpoint),
            config.ApiKey is not null,
            config.MaxTokensPerRun,
            config.UpdatedBy,
            config.UpdatedAt);
    }

    // DECISION: Uri.ToString() adds a "/" to a host-only URL ("http://ollama:11434/"), which is also what EF stores. The API shows the
    // address the admin typed, so the lone root slash is dropped; any other path, query or fragment is kept as is.
    private static string? FormatEndpoint(Uri? endpoint)
    {
        if (endpoint is null)
        {
            return null;
        }

        var text = endpoint.ToString();
        return endpoint.AbsolutePath == "/" && string.IsNullOrEmpty(endpoint.Query) && string.IsNullOrEmpty(endpoint.Fragment)
            ? text.TrimEnd('/')
            : text;
    }
}
