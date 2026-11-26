using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OllamaSharp;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>
/// Selects the client by <see cref="ProviderKind"/> and caches one per (kind, endpoint, model) (ADR 0097). Singleton: the cache is shared by
/// every request of the process and cleared by <see cref="AiProviderConfigChangedHandler"/>. The cached client keeps the
/// <c>HttpClient</c> of the named client of its endpoint, handed out by <see cref="IHttpClientFactory"/> (pooled handlers, no socket exhaustion).
/// </summary>
public sealed class LlmClientFactory(
    IHttpClientFactory httpClientFactory,
    IOptions<AiOllamaOptions> options,
    ILoggerFactory loggerFactory) : ILlmClientFactory
{
    private readonly ConcurrentDictionary<(ProviderKind Kind, string Endpoint, string Model), ILlmClient> _cache = new();

    private readonly ILlmClient _notSupportedYet = new FailingLlmClient(LlmErrors.ProviderNotSupportedYet);

    private readonly ILlmClient _invalidRequest = new FailingLlmClient(LlmErrors.InvalidRequest);

    public int CacheCount => _cache.Count;

    public ILlmClient Create(AiProviderConfig configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // The commercial provider is phase 2 of task 3.5a: no network, every call fails with the fixed error.
        return configuration.Kind == ProviderKind.Ollama ? CreateOllama(configuration) : _notSupportedYet;
    }

    public void ClearCache() => _cache.Clear();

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
        var key = (configuration.Kind, normalized.AbsoluteUri, configuration.Model);

        return _cache.GetOrAdd(key, static (cacheKey, state) =>
        {
            var httpClient = state.Factory.CreateClient(OllamaHttpClientConfigurator.NameFor(state.Endpoint));
            var chat = new OllamaApiClient(httpClient, cacheKey.Model);

            return new MeaiLlmClient(
                chat, cacheKey.Kind, cacheKey.Model, state.Options.Value.RequestTimeout, state.Logs.CreateLogger<MeaiLlmClient>());
        }, (Factory: httpClientFactory, Endpoint: normalized, Options: options, Logs: loggerFactory));
    }
}
