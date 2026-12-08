using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Providers;

/// <summary>Installation-wide AI provider configuration (single instance, Admin only).</summary>
public sealed class AiProviderConfig : AggregateRoot<AiProviderConfigId>
{
    /// <summary>Longest accepted model name (matches the column).</summary>
    public const int ModelMaxLength = 200;

    /// <summary>Largest <see cref="MaxUsdPerCall"/> the decimal(18,6) column holds.</summary>
    public const decimal MaxUsdPerCallLimit = 999_999_999_999.999999m;

    private AiProviderConfig()
    {
        Model = string.Empty;
    }

    private AiProviderConfig(
        ProviderKind kind,
        string model,
        Uri? endpoint,
        EncryptedSecret? apiKey,
        int maxTokensPerRun,
        UserId updatedBy,
        DateTimeOffset updatedAt)
        : base(AiProviderConfigId.Instance)
    {
        Kind = kind;
        Model = model;
        Endpoint = endpoint;
        ApiKey = apiKey;
        MaxTokensPerRun = maxTokensPerRun;
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt;
    }

    public ProviderKind Kind { get; private set; }

    public string Model { get; private set; }

    public Uri? Endpoint { get; private set; }

    public EncryptedSecret? ApiKey { get; private set; }

    public int MaxTokensPerRun { get; private set; }

    /// <summary>Set only for <see cref="ProviderKind.ClaudeCodeCli"/>; says what <see cref="ApiKey"/> holds.</summary>
    public CredentialKind? CredentialKind { get; private set; }

    /// <summary>Optional money cap of one provider call, in USD; only the Claude Code CLI uses it.</summary>
    public decimal? MaxUsdPerCall { get; private set; }

    public UserId UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<AiProviderConfig> Configure(
        ProviderKind kind,
        string? model,
        Uri? endpoint,
        EncryptedSecret? apiKey,
        int maxTokensPerRun,
        UserId actor,
        Role actorRole,
        DateTimeOffset now,
        CredentialKind? credentialKind = null,
        decimal? maxUsdPerCall = null)
    {
        var validation = Validate(kind, model, endpoint, apiKey, maxTokensPerRun, actor, actorRole, credentialKind, maxUsdPerCall);
        if (validation.IsFailure)
        {
            return Result.Failure<AiProviderConfig>(validation.Error);
        }

        var config = new AiProviderConfig(kind, model!.Trim(), endpoint, apiKey, maxTokensPerRun, actor, now);
        config.ApplyCallSettings(kind, credentialKind, maxUsdPerCall);
        config.Raise(new AiProviderConfigChanged(actor, Actor.Human(actor), now));
        return config;
    }

    public Result Update(
        ProviderKind kind,
        string? model,
        Uri? endpoint,
        EncryptedSecret? apiKey,
        int maxTokensPerRun,
        UserId actor,
        Role actorRole,
        DateTimeOffset now,
        CredentialKind? credentialKind = null,
        decimal? maxUsdPerCall = null)
    {
        var validation = Validate(kind, model, endpoint, apiKey, maxTokensPerRun, actor, actorRole, credentialKind, maxUsdPerCall);
        if (validation.IsFailure)
        {
            return validation;
        }

        Kind = kind;
        Model = model!.Trim();
        Endpoint = endpoint;
        ApiKey = apiKey;
        MaxTokensPerRun = maxTokensPerRun;
        UpdatedBy = actor;
        UpdatedAt = now;
        ApplyCallSettings(kind, credentialKind, maxUsdPerCall);
        Raise(new AiProviderConfigChanged(actor, Actor.Human(actor), now));
        return Result.Success();
    }

    private void ApplyCallSettings(ProviderKind kind, CredentialKind? credentialKind, decimal? maxUsdPerCall)
    {
        CredentialKind = kind == ProviderKind.ClaudeCodeCli ? credentialKind : null;
        MaxUsdPerCall = maxUsdPerCall is { } usd ? Math.Round(usd, 6) : null;
    }

    // DECISION: Update takes the final ApiKey value; "null keeps the existing key" is an application concern (A-8).
    // DECISION: Ollama requires an Endpoint, and an Ollama config may keep an ApiKey (it is simply unused).
    private static Result Validate(
        ProviderKind kind,
        string? model,
        Uri? endpoint,
        EncryptedSecret? apiKey,
        int maxTokensPerRun,
        UserId actor,
        Role actorRole,
        CredentialKind? credentialKind,
        decimal? maxUsdPerCall)
    {
        if (actorRole != Role.Admin)
        {
            return Result.Failure(AgentErrors.NotAdmin);
        }

        if (actor.Value == Guid.Empty)
        {
            return Result.Failure(AgentErrors.UserRequired);
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            return Result.Failure(AgentErrors.ModelRequired);
        }

        // The model is logged (ILlmClient failures), so a line break in it could forge a log line.
        if (model.Trim().Length > ModelMaxLength || HasControlCharacter(model.Trim()))
        {
            return Result.Failure(AgentErrors.ModelInvalid);
        }

        if (maxTokensPerRun <= 0)
        {
            return Result.Failure(AgentErrors.MaxTokensInvalid);
        }

        // DECISION: the amount is judged as stored (6 decimals): one that rounds to 0 or overflows the column is invalid too.
        if (maxUsdPerCall is { } usd && (usd > MaxUsdPerCallLimit || Math.Round(usd, 6) <= 0))
        {
            return Result.Failure(AgentErrors.MaxUsdInvalid);
        }

        // DECISION (C2): an endpoint on the CLI provider is refused, not ignored, whatever its shape.
        if (kind == ProviderKind.ClaudeCodeCli && endpoint is not null)
        {
            return Result.Failure(AgentErrors.EndpointNotAllowed);
        }

        if (endpoint is not null && !IsAllowedEndpoint(endpoint))
        {
            return Result.Failure(AgentErrors.EndpointInvalid);
        }

        return kind switch
        {
            ProviderKind.Commercial when apiKey is null => Result.Failure(AgentErrors.ApiKeyRequired),
            ProviderKind.Ollama when endpoint is null => Result.Failure(AgentErrors.EndpointRequired),
            ProviderKind.ClaudeCodeCli when apiKey is null => Result.Failure(AgentErrors.ApiKeyRequired),
            ProviderKind.ClaudeCodeCli when credentialKind is not { } stated || !Enum.IsDefined(stated) =>
                Result.Failure(AgentErrors.CredentialKindRequired),
            ProviderKind.Commercial or ProviderKind.Ollama or ProviderKind.ClaudeCodeCli => Result.Success(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown provider kind."),
        };
    }

    // The endpoint is stored in plain text and returned by the API, so it must not carry a secret: no user-info, query or fragment
    // (a lone "?" or "#" counts). OriginalString is what gets stored, so it is the text checked for control characters.
    private static bool IsAllowedEndpoint(Uri uri) =>
        uri.IsAbsoluteUri
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.UserInfo.Length == 0
        && uri.Query.Length == 0
        && uri.Fragment.Length == 0
        && !HasControlCharacter(uri.OriginalString);

    // U+2028 and U+2029 are not "control" characters, but log viewers break lines on them.
    private static bool HasControlCharacter(string text) => text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029');
}
