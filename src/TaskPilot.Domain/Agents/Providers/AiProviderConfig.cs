using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Providers;

/// <summary>Installation-wide AI provider configuration (single instance, Admin only).</summary>
public sealed class AiProviderConfig : AggregateRoot<AiProviderConfigId>
{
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
        DateTimeOffset now)
    {
        var validation = Validate(kind, model, endpoint, apiKey, maxTokensPerRun, actor, actorRole);
        if (validation.IsFailure)
        {
            return Result.Failure<AiProviderConfig>(validation.Error);
        }

        var config = new AiProviderConfig(kind, model!.Trim(), endpoint, apiKey, maxTokensPerRun, actor, now);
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
        DateTimeOffset now)
    {
        var validation = Validate(kind, model, endpoint, apiKey, maxTokensPerRun, actor, actorRole);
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
        Raise(new AiProviderConfigChanged(actor, Actor.Human(actor), now));
        return Result.Success();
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
        Role actorRole)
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

        if (maxTokensPerRun <= 0)
        {
            return Result.Failure(AgentErrors.MaxTokensInvalid);
        }

        if (endpoint is not null && !IsHttpUrl(endpoint))
        {
            return Result.Failure(AgentErrors.EndpointInvalid);
        }

        return kind switch
        {
            ProviderKind.Commercial when apiKey is null => Result.Failure(AgentErrors.ApiKeyRequired),
            ProviderKind.Ollama when endpoint is null => Result.Failure(AgentErrors.EndpointRequired),
            ProviderKind.Commercial or ProviderKind.Ollama => Result.Success(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown provider kind."),
        };
    }

    private static bool IsHttpUrl(Uri uri) =>
        uri.IsAbsoluteUri && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
