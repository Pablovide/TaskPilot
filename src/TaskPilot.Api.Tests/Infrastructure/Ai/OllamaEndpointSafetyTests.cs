using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai;

namespace TaskPilot.Api.Tests.Infrastructure.Ai;

/// <summary>
/// The registered Ollama named client (real <c>AddAi</c>, real <c>IHttpClientFactory</c> and handler) against loopback servers:
/// redirects are not followed (R1-02) and, with the shipped logging settings, the endpoint is not logged (R1-01).
/// </summary>
public sealed class OllamaEndpointSafetyTests
{
    private const string PathToken = "CANARYPATHTOKEN";

    private static async Task<(WebApplication App, string Url)> Server(RequestDelegate handler)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.Run(handler);
        await app.StartAsync();
        return (app, app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());
    }

    private static Task Answer(HttpContext context)
    {
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(AiTestSupport.OllamaChatJson("{\"ok\":true}"));
    }

    private static async Task<LlmResult<ConnectionProbeOutput>> Probe(ServiceProvider provider, string endpoint) =>
        await provider.GetRequiredService<LlmClientFactory>()
            .Create(AiTestSupport.Config(ProviderKind.Ollama, endpoint))
            .CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

    private static ServiceProvider Services(IConfiguration configuration, ILoggerProvider? logs = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder =>
        {
            builder.AddConfiguration(configuration.GetSection("Logging"));
            if (logs is not null)
            {
                builder.AddProvider(logs);
            }
        });
        services.AddAi(configuration);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(StatusCodes.Status301MovedPermanently)]
    [InlineData(StatusCodes.Status302Found)]
    [InlineData(StatusCodes.Status307TemporaryRedirect)]
    [InlineData(StatusCodes.Status308PermanentRedirect)]
    public async Task ARedirectIsNotFollowedAndIsProviderUnavailable(int status)
    {
        var secondHostCalls = 0;
        var (target, targetUrl) = await Server(context =>
        {
            Interlocked.Increment(ref secondHostCalls);
            return Answer(context);
        });
        await using var disposeTarget = target;
        var firstHostCalls = 0;
        var (redirector, redirectorUrl) = await Server(context =>
        {
            Interlocked.Increment(ref firstHostCalls);
            context.Response.StatusCode = status;
            context.Response.Headers.Location = targetUrl + "/other/internal/path";
            return Task.CompletedTask;
        });
        await using var disposeRedirector = redirector;
        await using var provider = Services(new ConfigurationBuilder().Build());

        var result = await Probe(provider, redirectorUrl);

        Assert.True(result.IsFailure);
        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
        Assert.Equal(1, firstHostCalls);
        Assert.Equal(0, secondHostCalls);
    }

    [Theory]
    [InlineData("TaskPilot.Api")]
    [InlineData("TaskPilot.Worker")]
    public async Task TheEndpointIsNotLoggedWithTheShippedSettings(string host)
    {
        var (server, url) = await Server(Answer);
        await using var disposeServer = server;
        // The shipped file itself, so removing the filter from it fails this test.
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(SourceRoot(), host, "appsettings.json")).Build();
        var logs = new RecordingLoggerProvider();
        await using var provider = Services(configuration, logs);

        var reachable = await Probe(provider, $"{url}/{PathToken}");
        var unreachable = await Probe(provider, $"http://127.0.0.1:1/{PathToken}");

        Assert.True(reachable.IsSuccess, reachable.IsFailure ? reachable.Error.Code : null);
        Assert.True(unreachable.IsFailure);
        Assert.NotEmpty(logs.Lines); // the failed call is logged, so the capture works
        Assert.All(logs.Lines, line =>
        {
            Assert.DoesNotContain(PathToken, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task WithoutTheFilterTheCategoriesStillDoNotNameTheEndpoint()
    {
        var (server, url) = await Server(Answer);
        await using var disposeServer = server;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:LogLevel:Default"] = "Trace" })
            .Build();
        var logs = new RecordingLoggerProvider();
        await using var provider = Services(configuration, logs);

        await Probe(provider, $"{url}/{PathToken}");

        Assert.Contains(logs.Categories, c => c.StartsWith("System.Net.Http.HttpClient.taskpilot-ollama-", StringComparison.Ordinal));
        Assert.All(logs.Categories, c => Assert.DoesNotContain(PathToken, c, StringComparison.OrdinalIgnoreCase));
        // The Information messages do carry the request URI, which is why the shipped settings raise the level.
        Assert.Contains(logs.Lines, line => line.Contains(PathToken, StringComparison.OrdinalIgnoreCase));
    }

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TaskPilot.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("TaskPilot.slnx was not found above the test output.");
    }

    /// <summary>Records "category: message exception" of every entry that passes the filters (what a console sink would print).</summary>
    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, string Line)> _entries = new();

        public IReadOnlyList<string> Lines => [.. _entries.Select(e => e.Line)];

        public IReadOnlyList<string> Categories => [.. _entries.Select(e => e.Category)];

        public ILogger CreateLogger(string categoryName) => new Recorder(categoryName, _entries);

        public void Dispose()
        {
        }

        private sealed class Recorder(string category, ConcurrentQueue<(string, string)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue((category, $"{category}: {formatter(state, exception)} {exception}"));
        }
    }
}
