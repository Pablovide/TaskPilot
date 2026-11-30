namespace TaskPilot.Api.Auth;

public static class AuthPolicies
{
    public const string AdminOnly = "AdminOnly";

    public const string LoginRateLimit = "auth-login";

    public const string RefreshRateLimit = "auth-refresh";

    public const string PasswordRateLimit = "auth-password";

    public const string AiProviderTestRateLimit = "admin-ai-provider-test";

    public const string RepositorySyncRateLimit = "project-repository-sync";
}
