using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>
/// Configures every named client <c>taskpilot-ollama-{hash of the endpoint}</c> on demand (endpoints are runtime configuration, so they
/// cannot be registered at startup): base address looked up by name, <c>SocketsHttpHandler</c> with the short connect timeout and no
/// redirects, a pooled connection lifetime so DNS changes are seen, and an infinite <c>HttpClient.Timeout</c> because the per-call linked
/// token enforces the request timeout. The name never contains the endpoint, because <c>IHttpClientFactory</c> puts it into its log
/// categories; the Api and Worker settings also set those categories to Warning, since their Information messages carry the request URI.
/// </summary>
public sealed class OllamaHttpClientConfigurator(IOptions<AiOllamaOptions> options) : IConfigureNamedOptions<HttpClientFactoryOptions>
{
    public const string NamePrefix = "taskpilot-ollama-";

    // Name to base address. Static because NameFor is; the name is derived from the address, so an entry never changes meaning.
    private static readonly ConcurrentDictionary<string, Uri> Endpoints = new(StringComparer.Ordinal);

    public static string NameFor(Uri endpoint)
    {
        var normalized = Normalize(endpoint);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized.AbsoluteUri));
        var name = NamePrefix + Convert.ToHexStringLower(hash.AsSpan(0, 16));
        Endpoints.TryAdd(name, normalized);
        return name;
    }

    /// <summary>The base address of a name produced by <see cref="NameFor"/>.</summary>
    public static bool TryGetEndpoint(string name, [NotNullWhen(true)] out Uri? endpoint) => Endpoints.TryGetValue(name, out endpoint);

    public static Uri Normalize(Uri endpoint)
    {
        var text = endpoint.AbsoluteUri;
        return text.EndsWith('/') ? endpoint : new Uri(text + "/");
    }

    public void Configure(HttpClientFactoryOptions options1) { }

    public void Configure(string? name, HttpClientFactoryOptions clientOptions)
    {
        if (name is null || !TryGetEndpoint(name, out var baseAddress))
        {
            return;
        }

        var connectTimeout = options.Value.ConnectTimeout;

        clientOptions.HttpClientActions.Add(client =>
        {
            client.BaseAddress = baseAddress;
            client.Timeout = Timeout.InfiniteTimeSpan;
        });
        clientOptions.HttpMessageHandlerBuilderActions.Add(builder =>
            builder.PrimaryHandler = new SocketsHttpHandler
            {
                // A redirect would re-send the prompt (307) or issue a GET (302) to a place the admin never configured.
                AllowAutoRedirect = false,
                ConnectTimeout = connectTimeout,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            });
    }
}
