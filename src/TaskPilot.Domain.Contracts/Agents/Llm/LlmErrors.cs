using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

public static class LlmErrors
{
    public static readonly DomainError InvalidOutput = DomainError.Validation("Llm.InvalidOutput", "The provider output did not match the requested structured contract.");
    public static readonly DomainError ProviderUnavailable = DomainError.Failure("Llm.ProviderUnavailable", "The configured LLM provider is unavailable.");
    public static readonly DomainError RateLimited = DomainError.Failure("Llm.RateLimited", "The configured LLM provider rate limited the request.");
    public static readonly DomainError InvalidRequest = DomainError.Validation("Llm.InvalidRequest", "The LLM request is invalid.");
    public static readonly DomainError ModelNotAvailable = DomainError.Failure("Llm.ModelNotAvailable", "The configured model is not available on the LLM provider.");
    public static readonly DomainError ContextTooLarge = DomainError.Failure("Llm.ContextTooLarge", "The request is too large for the context window of the configured model.");

    public static readonly DomainError AuthenticationFailed = DomainError.Failure("Llm.AuthenticationFailed", "The LLM provider rejected the credential.");
    public static readonly DomainError ProviderNotInstalled = DomainError.Failure("Llm.ProviderNotInstalled", "The Claude Code CLI is not installed or cannot run.");
    public static readonly DomainError BudgetExceeded = DomainError.Failure("Llm.BudgetExceeded", "The call reached its maximum cost.");

    // The description is the message of O1 verbatim; TestAiProvider returns the same text (AiProviderTestMessages.NotSupportedYet).
    public static readonly DomainError ProviderNotSupportedYet = DomainError.Failure("Llm.ProviderNotSupportedYet", AiProviderTestMessages.NotSupportedYet);
}
