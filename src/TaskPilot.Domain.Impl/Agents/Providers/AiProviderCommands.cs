using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Providers;

/// <summary>
/// ConfigureAiProvider (task 3.5a O8, ADR 0099): the upsert of the singleton. The API key is protected here, before it reaches the
/// domain, so the aggregate only ever holds ciphertext. <c>now</c> is a parameter (B12).
/// </summary>
public sealed class AiProviderCommands(
    IAiProviderConfigRepository repository, ISecretProtector protector, IOptimisticUnitOfWork unitOfWork)
{
    // A concurrent first configuration (both see no row) or a concurrent edit loses on the save; reloading makes the retry an update.
    private const int MaxAttempts = 3;

    public async Task<Result<ConfigureAiProviderOutcome>> ConfigureAsync(
        UserId actor,
        Role actorRole,
        ProviderKind kind,
        string? model,
        string? endpoint,
        string? apiKey,
        int maxTokensPerRun,
        DateTimeOffset now,
        CredentialKind? credentialKind = null,
        decimal? maxUsdPerCall = null,
        CancellationToken cancellationToken = default)
    {
        // The API policy already answered 403 Auth.AdminRequired; the domain checks again, and a non-admin must not reach the protector.
        if (actorRole != Role.Admin)
        {
            return Result.Failure<ConfigureAiProviderOutcome>(AgentErrors.NotAdmin);
        }

        if (!Enum.IsDefined(kind))
        {
            // DECISION: a number outside the enum is normally refused by the API binder ([EnumDataType]); this guard keeps the aggregate
            // (which throws on an unknown kind) from ever seeing it. It reuses the generic validation error Llm.InvalidRequest.
            return Result.Failure<ConfigureAiProviderOutcome>(LlmErrors.InvalidRequest);
        }

        if (!TryParseEndpoint(endpoint, out var uri))
        {
            // The CLI kind refuses any endpoint (A4), including text that is not even a URI.
            return Result.Failure<ConfigureAiProviderOutcome>(
                kind == ProviderKind.ClaudeCodeCli ? AgentErrors.EndpointNotAllowed : AgentErrors.EndpointInvalid);
        }

        EncryptedSecret? newKey = null;
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            var protectedKey = protector.Protect(apiKey.Trim());
            if (protectedKey.IsFailure)
            {
                return Result.Failure<ConfigureAiProviderOutcome>(protectedKey.Error);
            }

            newKey = protectedKey.Value;
        }

        for (var attempt = 1; ; attempt++)
        {
            var outcome = await ApplyAsync(actor, actorRole, kind, model, uri, newKey, maxTokensPerRun, now, credentialKind, maxUsdPerCall, cancellationToken);
            if (outcome.IsSuccess || outcome.Error != ConcurrencyErrors.PreconditionFailed)
            {
                return outcome;
            }

            unitOfWork.DiscardChanges();
            if (attempt >= MaxAttempts)
            {
                return Result.Failure<ConfigureAiProviderOutcome>(ConcurrencyErrors.Conflict);
            }
        }
    }

    private async Task<Result<ConfigureAiProviderOutcome>> ApplyAsync(
        UserId actor, Role actorRole, ProviderKind kind, string? model, Uri? endpoint, EncryptedSecret? newKey, int maxTokensPerRun,
        DateTimeOffset now, CredentialKind? credentialKind, decimal? maxUsdPerCall, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAsync(cancellationToken);
        bool created;
        AiProviderConfig config;
        if (existing is null)
        {
            var configured = AiProviderConfig.Configure(kind, model, endpoint, newKey, maxTokensPerRun, actor, actorRole, now, credentialKind, maxUsdPerCall);
            if (configured.IsFailure)
            {
                return Result.Failure<ConfigureAiProviderOutcome>(configured.Error);
            }

            config = configured.Value;
            await repository.AddAsync(config, cancellationToken);
            created = true;
        }
        else
        {
            // Omitted key keeps the stored one (domain DECISION A-8); there is no way to clear it through the API.
            var key = newKey ?? (CanKeepStoredKey(existing, kind, credentialKind) ? existing.ApiKey : null);
            var updated = existing.Update(kind, model, endpoint, key, maxTokensPerRun, actor, actorRole, now, credentialKind, maxUsdPerCall);
            if (updated.IsFailure)
            {
                return Result.Failure<ConfigureAiProviderOutcome>(updated.Error);
            }

            config = existing;
            await repository.UpdateAsync(config, cancellationToken);
            created = false;
        }

        var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
        return saved.IsFailure
            ? Result.Failure<ConfigureAiProviderOutcome>(saved.Error)
            : Result.Success(new ConfigureAiProviderOutcome(AiProviderReadModel.From(config), created));
    }

    // DECISION (ADR 0150): the CLI gets a stored credential only if it was saved for the CLI and as the same credential kind;
    // otherwise the domain answers Agents.ApiKeyRequired. A missing credentialKind keeps it, so the domain names the real problem.
    private static bool CanKeepStoredKey(AiProviderConfig existing, ProviderKind kind, CredentialKind? credentialKind) =>
        kind != ProviderKind.ClaudeCodeCli
        || (existing.Kind == ProviderKind.ClaudeCodeCli && (credentialKind is null || credentialKind == existing.CredentialKind));

    private static bool TryParseEndpoint(string? text, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        // A relative or malformed text becomes Agents.EndpointInvalid here; the scheme check stays in the aggregate.
        return Uri.TryCreate(text.Trim(), UriKind.Absolute, out uri);
    }
}
