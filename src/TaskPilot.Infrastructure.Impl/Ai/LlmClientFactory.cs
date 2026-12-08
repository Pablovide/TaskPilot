using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OllamaSharp;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai.ClaudeCode;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>
/// Selects the client by <see cref="ProviderKind"/> and caches one per (kind, endpoint, model) (ADR 0097); the CLI provider per (kind, model,
/// credential kind, hash of the protected credential, money cap) (A13). Singleton: the cache is shared by
/// every request of the process and cleared by <see cref="AiProviderConfigChangedHandler"/>. The cached client keeps the
/// <c>HttpClient</c> of the named client of its endpoint, handed out by <see cref="IHttpClientFactory"/> (pooled handlers, no socket exhaustion).
/// </summary>
public sealed class LlmClientFactory(
    IHttpClientFactory httpClientFactory,
    IOptions<AiOllamaOptions> options,
    ILoggerFactory loggerFactory,
    ClaudeCodeClientFactory? claudeCode = null) : ILlmClientFactory
{
    private readonly ConcurrentDictionary<CacheKey, ILlmClient> _cache = new();

    private readonly ILlmClient _notSupportedYet = new FailingLlmClient(LlmErrors.ProviderNotSupportedYet);

    private readonly ILlmClient _invalidRequest = new FailingLlmClient(LlmErrors.InvalidRequest);

    public int CacheCount => _cache.Count;

    public ILlmClient Create(AiProviderConfig configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // The commercial provider is phase 2 of task 3.5a: no network, every call fails with the fixed error.
        return configuration.Kind switch
        {
            ProviderKind.Ollama => CreateOllama(configuration),
            ProviderKind.ClaudeCodeCli when claudeCode is not null => CreateClaudeCode(claudeCode, configuration),
            _ => _notSupportedYet,
        };
    }

    public void ClearCache() => _cache.Clear();

    private ILlmClient CreateClaudeCode(ClaudeCodeClientFactory factory, AiProviderConfig configuration)
    {
        var secretHash = configuration.ApiKey is { } secret
            ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret.Ciphertext)))
            : string.Empty;
        var key = new CacheKey(
            configuration.Kind, string.Empty, configuration.Model, configuration.CredentialKind, secretHash, configuration.MaxUsdPerCall);

        return _cache.GetOrAdd(key, static (_, state) => state.Factory.Create(state.Configuration), (Factory: factory, Configuration: configuration));
    }

    private ILlmClient CreateOllama(AiProviderConfig configuration)
    {
        var endpoint = configuration.Endpoint;
        if (endpoint is null || !endpoint.IsAbsoluteUri
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(configuration.Model))
        {
            // O5 endpoint check (the domain validates too): never reaches the network.
            return _invalidRequest;
        }

        var normalized = OllamaHttpClientConfigurator.Normalize(endpoint);
        var key = new CacheKey(configuration.Kind, normalized.AbsoluteUri, configuration.Model);

        return _cache.GetOrAdd(key, static (cacheKey, state) =>
        {
            var httpClient = state.Factory.CreateClient(OllamaHttpClientConfigurator.NameFor(state.Endpoint));
            var chat = new OllamaApiClient(httpClient, cacheKey.Model);

            return new MeaiLlmClient(
                chat, cacheKey.Kind, cacheKey.Model, state.Options.Value.RequestTimeout, state.Logs.CreateLogger<MeaiLlmClient>());
        }, (Factory: httpClientFactory, Endpoint: normalized, Options: options, Logs: loggerFactory));
    }

    private sealed record CacheKey(
        ProviderKind Kind,
        string Endpoint,
        string Model,
        CredentialKind? CredentialKind = null,
        string SecretHash = "",
        decimal? MaxUsdPerCall = null);
}
