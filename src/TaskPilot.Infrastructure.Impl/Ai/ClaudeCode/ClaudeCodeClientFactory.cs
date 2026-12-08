using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>
/// Builds the clients of the CLI provider for <see cref="LlmClientFactory"/> (A13). A singleton, so its semaphore limits the CLI
/// processes of the whole host, whatever clients the cache drops.
/// </summary>
public sealed class ClaudeCodeClientFactory(
    IOptions<ClaudeCodeOptions> options,
    IProcessRunner runner,
    ISecretProtector protector,
    ILoggerFactory loggerFactory,
    bool isDevelopment) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(options.Value.Concurrency, options.Value.Concurrency);

    /// <summary>The client of a configuration; one that always fails when the configuration cannot work.</summary>
    public ILlmClient Create(AiProviderConfig configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (configuration.ApiKey is null || configuration.CredentialKind is not { } kind || string.IsNullOrWhiteSpace(configuration.Model))
        {
            return new FailingLlmClient(LlmErrors.InvalidRequest);
        }

        // DECISION: a stored credential that cannot be decrypted, or is not one line of text, reads as a rejected credential: the
        // fix is the same, enter it again.
        var secret = protector.Unprotect(configuration.ApiKey);
        var credential = secret.IsSuccess ? secret.Value.Trim() : string.Empty;
        if (credential.Length == 0 || credential.Any(char.IsControl))
        {
            return new FailingLlmClient(LlmErrors.AuthenticationFailed);
        }

        return new ClaudeCodeLlmClient(
            configuration.Model, credential, kind, configuration.MaxUsdPerCall, options.Value, runner, _slots, isDevelopment,
            loggerFactory.CreateLogger<ClaudeCodeLlmClient>());
    }

    public void Dispose() => _slots.Dispose();
}
