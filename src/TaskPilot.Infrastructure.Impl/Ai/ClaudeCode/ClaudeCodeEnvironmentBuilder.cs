using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>
/// The whole environment of the CLI process (C3, ADR 0148): it starts empty and nothing of the host is copied but PATH and the proxy
/// variables. Pure: the host is read through <c>hostVariable</c>.
/// </summary>
public static class ClaudeCodeEnvironmentBuilder
{
    public const string OAuthTokenVariable = "CLAUDE_CODE_OAUTH_TOKEN";

    public const string ApiKeyVariable = "ANTHROPIC_API_KEY";

    private static readonly string[] ProxyVariables = ["HTTP_PROXY", "HTTPS_PROXY", "NO_PROXY", "http_proxy", "https_proxy", "no_proxy"];

    /// <param name="home">The per-call HOME.</param>
    /// <param name="configDirectory">The per-call CLAUDE_CONFIG_DIR.</param>
    /// <param name="credential">The plaintext credential, or null for a process that needs none (<c>--version</c>).</param>
    /// <param name="credentialKind">Which variable carries <paramref name="credential"/>.</param>
    /// <param name="hostVariable">Reads a variable of the host process.</param>
    public static IReadOnlyDictionary<string, string> Build(
        string home,
        string configDirectory,
        string? credential,
        CredentialKind credentialKind,
        Func<string, string?> hostVariable)
    {
        ArgumentNullException.ThrowIfNull(hostVariable);

        var environment = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PATH"] = hostVariable("PATH") ?? string.Empty,
            ["HOME"] = home,
            ["CLAUDE_CONFIG_DIR"] = configDirectory,
            // A16, names checked against code.claude.com/docs/en/env-vars (CLI 2.1.339).
            ["DISABLE_AUTOUPDATER"] = "1",
            ["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1",
            // Review 1 R1-01: without it the CLI expands "@<path>" found in stdin (task text, comments, repository files) and sends
            // that file to the provider even with no tools. Reproduced on Linux with the image's CLI 2.1.339; this variable stops it.
            ["CLAUDE_CODE_DISABLE_ATTACHMENTS"] = "1",
        };

        if (credential is not null)
        {
            environment[credentialKind == CredentialKind.OAuthToken ? OAuthTokenVariable : ApiKeyVariable] = credential;
        }

        foreach (var name in ProxyVariables)
        {
            if (hostVariable(name) is { Length: > 0 } value)
            {
                environment[name] = value;
            }
        }

        return environment;
    }
}
