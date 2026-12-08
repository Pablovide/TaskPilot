namespace TaskPilot.Domain.Agents.Providers;

/// <summary>Which kind of credential a <see cref="ProviderKind.ClaudeCodeCli"/> configuration stores (ADR 0145).</summary>
public enum CredentialKind
{
    ApiKey = 0,
    OAuthToken = 1,
}
