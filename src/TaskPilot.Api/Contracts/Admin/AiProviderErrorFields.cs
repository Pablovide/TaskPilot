using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Contracts.Admin;

/// <summary>The request field an AI provider validation error belongs to, so a 400 carries <c>errors[field]</c> (conventions 2.1).</summary>
internal static class AiProviderErrorFields
{
    public static string? For(DomainError error) => error.Code switch
    {
        "Agents.ModelRequired" or "Agents.ModelInvalid" => "model",
        "Agents.MaxTokensInvalid" => "maxTokensPerRun",
        "Agents.EndpointRequired" or "Agents.EndpointInvalid" or "Agents.EndpointNotAllowed" => "endpoint",
        "Agents.CredentialKindRequired" => "credentialKind",
        "Agents.MaxUsdInvalid" => "maxUsdPerCall",
        "Agents.ApiKeyRequired" => "apiKey",
        "Llm.InvalidRequest" => "kind",
        _ => null,
    };
}
