namespace TaskPilot.Domain.Agents.Providers;

/// <summary>
/// The fixed, sanitized <c>message</c> values of TestAiProvider (admin.yaml, AiProviderTestResult). One string per failure
/// class: no response body, address, exception text or model output ever reaches the client (SSRF, task 3.5a O5).
/// The same strings are listed in the OpenAPI description; a unit test keeps both in step.
/// </summary>
public static class AiProviderTestMessages
{
    /// <summary>Connection refused, DNS failure, timeout or a 5xx (Llm.ProviderUnavailable).</summary>
    public const string Unreachable = "The AI provider could not be reached. Check the endpoint and that the server is running.";

    /// <summary>The server answered but does not have the configured model (Llm.ModelNotAvailable).</summary>
    public const string ModelNotAvailable = "The configured model is not available on the AI provider.";

    /// <summary>The server answered with output that does not match the requested contract (Llm.InvalidOutput).</summary>
    public const string InvalidOutput = "The AI provider answered, but not in the expected format.";

    /// <summary>The server answered 429 (Llm.RateLimited).</summary>
    public const string RateLimited = "The AI provider is rate limiting requests. Try again later.";

    /// <summary>The configured kind has no adapter yet (Llm.ProviderNotSupportedYet); the message of O1.</summary>
    public const string NotSupportedYet = "The commercial provider arrives in phase 2 of task 3.5a";

    /// <summary>The credential was rejected or expired (Llm.AuthenticationFailed).</summary>
    public const string AuthenticationFailed = "The AI provider rejected the credential. Check it or create a new one.";

    /// <summary>The CLI binary is missing or cannot run (Llm.ProviderNotInstalled).</summary>
    public const string ProviderNotInstalled = "The Claude Code CLI is not installed or cannot run on this server.";

    /// <summary>The per-call money cap was reached (Llm.BudgetExceeded).</summary>
    public const string BudgetExceeded = "The call reached the configured maximum USD per call.";

    /// <summary>Any other failure (for example Llm.ContextTooLarge or Llm.InvalidRequest).</summary>
    public const string Generic = "The connection test failed.";
}
