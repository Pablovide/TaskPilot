using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>
/// Configures every named client <c>taskpilot-ollama|endpoint</c> on demand (endpoints are runtime configuration, so they cannot be
/// registered at startup): base address from the name, <c>SocketsHttpHandler</c> with the short connect timeout, a pooled connection
/// lifetime so DNS changes are seen, and an infinite <c>HttpClient.Timeout</c> because the per-call linked token enforces the request timeout.
/// </summary>
public sealed class OllamaHttpClientConfigurator(IOptions<AiOllamaOptions> options) : IConfigureNamedOptions<HttpClientFactoryOptions>
{
    public const string NamePrefix = "taskpilot-ollama|";

    public static string NameFor(Uri endpoint) => NamePrefix + Normalize(endpoint).AbsoluteUri;

    public static Uri Normalize(Uri endpoint)
    {
        var text = endpoint.AbsoluteUri;
        return text.EndsWith('/') ? endpoint : new Uri(text + "/");
    }

    public void Configure(HttpClientFactoryOptions options1) { }

    public void Configure(string? name, HttpClientFactoryOptions clientOptions)
    {
        if (name is null || !name.StartsWith(NamePrefix, StringComparison.Ordinal))
        {
            return;
        }

        var baseAddress = new Uri(name[NamePrefix.Length..], UriKind.Absolute);
        var connectTimeout = options.Value.ConnectTimeout;

        clientOptions.HttpClientActions.Add(client =>
        {
            client.BaseAddress = baseAddress;
            client.Timeout = Timeout.InfiniteTimeSpan;
        });
        clientOptions.HttpMessageHandlerBuilderActions.Add(builder =>
            builder.PrimaryHandler = new SocketsHttpHandler
            {
                ConnectTimeout = connectTimeout,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            });
    }
}
