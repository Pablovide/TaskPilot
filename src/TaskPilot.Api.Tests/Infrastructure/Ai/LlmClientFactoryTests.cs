using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure;
using TaskPilot.Infrastructure.Ai;
using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Api.Tests.Infrastructure.Ai;

public class LlmClientFactoryTests
{
    private static (LlmClientFactory Factory, FakeHttpClientFactory Http) Build(Func<string, HttpMessageHandler>? handlerFor = null)
    {
        var http = new FakeHttpClientFactory(handlerFor ?? (_ => new FakeHandler((_, _) =>
            Task.FromResult(FakeHandler.Json(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true}"))))));
        return (new LlmClientFactory(http, Options.Create(new AiOllamaOptions()), NullLoggerFactory.Instance), http);
    }

    [Fact]
    public void OllamaConfigGetsARealClientAndTheSameInstanceIsReused()
    {
        var (factory, http) = Build();
        var config = AiTestSupport.Config(ProviderKind.Ollama);

        var first = factory.Create(config);
        var second = factory.Create(AiTestSupport.Config(ProviderKind.Ollama));

        Assert.IsType<MeaiLlmClient>(first);
        Assert.Same(first, second);
        Assert.Equal(1, factory.CacheCount);
        Assert.Single(http.Names);
    }

    [Fact]
    public void ADifferentModelOrEndpointGetsADifferentClient()
    {
        var (factory, _) = Build();

        var a = factory.Create(AiTestSupport.Config(ProviderKind.Ollama));
        var otherModel = factory.Create(AiTestSupport.Config(ProviderKind.Ollama, model: "qwen2.5:3b"));
        var otherEndpoint = factory.Create(AiTestSupport.Config(ProviderKind.Ollama, endpoint: "http://other:11434"));

        Assert.NotSame(a, otherModel);
        Assert.NotSame(a, otherEndpoint);
        Assert.Equal(3, factory.CacheCount);
    }

    [Fact]
    public void OneHttpClientNamePerEndpointAndTheNameCarriesTheNormalizedEndpoint()
    {
        var (factory, http) = Build();

        factory.Create(AiTestSupport.Config(ProviderKind.Ollama, "http://ollama:11434", "m1"));
        factory.Create(AiTestSupport.Config(ProviderKind.Ollama, "http://ollama:11434/", "m2"));
        factory.Create(AiTestSupport.Config(ProviderKind.Ollama, "http://other:11434", "m1"));

        Assert.Equal(
            ["taskpilot-ollama|http://ollama:11434/", "taskpilot-ollama|http://ollama:11434/", "taskpilot-ollama|http://other:11434/"],
            http.Names);
        Assert.Equal(2, http.Names.Distinct().Count());
    }

    [Fact]
    public async Task CommercialReturnsAClientThatAlwaysFailsNotSupportedYetWithoutTheNetwork()
    {
        var (factory, http) = Build(_ => throw new InvalidOperationException("network must not be used"));
        var client = factory.Create(AiTestSupport.Config(ProviderKind.Commercial, endpoint: null));

        var result = await client.CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.ProviderNotSupportedYet, result.Error);
        Assert.Empty(http.Names);
        Assert.Equal(0, factory.CacheCount);
    }

    [Fact]
    public async Task OllamaCallGoesThroughTheNamedClientBaseAddress()
    {
        Uri? seen = null;
        var (factory, _) = Build(_ => new FakeHandler((request, _) =>
        {
            seen = request.RequestUri;
            return Task.FromResult(FakeHandler.Json(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true}")));
        }));

        var result = await factory.Create(AiTestSupport.Config(ProviderKind.Ollama))
            .CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Uri("http://ollama:11434/api/chat"), seen);
    }

    [Fact]
    public void ClearCacheDropsTheClients()
    {
        var (factory, _) = Build();
        var before = factory.Create(AiTestSupport.Config(ProviderKind.Ollama));

        factory.ClearCache();
        var after = factory.Create(AiTestSupport.Config(ProviderKind.Ollama));

        Assert.NotSame(before, after);
        Assert.Equal(1, factory.CacheCount);
    }

    [Fact]
    public async Task EndpointOtherThanHttpOrHttpsIsInvalidRequestWithoutTheNetwork()
    {
        var (factory, http) = Build();
        var config = AiTestSupport.Config(ProviderKind.Ollama);
        // The domain refuses such an endpoint, so the aggregate cannot carry one; a stand-in subclass is not possible (sealed).
        // The factory check is therefore exercised through a config whose Endpoint was loaded from storage: reflection sets it.
        typeof(AiProviderConfig).GetProperty(nameof(AiProviderConfig.Endpoint))!.SetValue(config, new Uri("file:///etc/passwd"));

        var result = await factory.Create(config).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
        Assert.Empty(http.Names);
    }

    [Fact]
    public async Task EndpointMissingIsInvalidRequest()
    {
        var (factory, _) = Build();
        var config = AiTestSupport.Config(ProviderKind.Ollama);
        typeof(AiProviderConfig).GetProperty(nameof(AiProviderConfig.Endpoint))!.SetValue(config, null);

        var result = await factory.Create(config).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
    }

    private static ServiceProvider BuildRegistered(IDictionary<string, string?>? settings = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new Dictionary<string, string?>()).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<IDomainEventDispatcher, InProcessDomainEventDispatcher>();
        services.AddAi(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact]
    public async Task TheRealDispatcherFindsTheHandlerAndItClearsTheCache()
    {
        await using var provider = BuildRegistered();
        var factory = provider.GetRequiredService<LlmClientFactory>();
        var before = factory.Create(AiTestSupport.Config(ProviderKind.Ollama));
        Assert.Equal(1, factory.CacheCount);

        using (var scope = provider.CreateScope())
        {
            var handlers = scope.ServiceProvider.GetServices<IDomainEventHandler<AiProviderConfigChanged>>().ToList();
            Assert.IsType<AiProviderConfigChangedHandler>(Assert.Single(handlers));

            var dispatcher = scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>();
            await dispatcher.DispatchAsync([new AiProviderConfigChanged(new(Guid.NewGuid()), Actor.Agent(), DateTimeOffset.UnixEpoch)], CancellationToken.None);
        }

        Assert.Equal(0, factory.CacheCount);
        Assert.NotSame(before, factory.Create(AiTestSupport.Config(ProviderKind.Ollama)));
    }

    [Fact]
    public void FactoryIsASingletonSharedByTheInterfaceAndTheConcreteType()
    {
        using var provider = BuildRegistered();

        Assert.Same(provider.GetRequiredService<ILlmClientFactory>(), provider.GetRequiredService<LlmClientFactory>());
    }

    [Fact]
    public void DefaultOptionsAreFiveHundredAndFiveSecondsAndBindFromConfiguration()
    {
        using var defaults = BuildRegistered();
        var o = defaults.GetRequiredService<IOptions<AiOllamaOptions>>().Value;
        Assert.Equal(300, o.RequestTimeoutSeconds);
        Assert.Equal(5, o.ConnectTimeoutSeconds);

        using var bound = BuildRegistered(new Dictionary<string, string?>
        {
            ["Ai:Ollama:RequestTimeoutSeconds"] = "42",
            ["Ai:Ollama:ConnectTimeoutSeconds"] = "2",
        });
        var b = bound.GetRequiredService<IOptions<AiOllamaOptions>>().Value;
        Assert.Equal(TimeSpan.FromSeconds(42), b.RequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(2), b.ConnectTimeout);
    }

    [Fact]
    public void NamedClientIsConfiguredPerEndpointWithBaseAddressAndInfiniteTimeout()
    {
        using var provider = BuildRegistered();
        var httpFactory = provider.GetRequiredService<IHttpClientFactory>();

        using var client = httpFactory.CreateClient(OllamaHttpClientConfigurator.NameFor(new Uri("http://ollama:11434")));
        using var other = httpFactory.CreateClient(OllamaHttpClientConfigurator.NameFor(new Uri("http://elsewhere:9999")));

        Assert.Equal(new Uri("http://ollama:11434/"), client.BaseAddress);
        Assert.Equal(new Uri("http://elsewhere:9999/"), other.BaseAddress);
        Assert.Equal(Timeout.InfiniteTimeSpan, client.Timeout);

        var options = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>()
            .Get(OllamaHttpClientConfigurator.NameFor(new Uri("http://ollama:11434")));
        Assert.NotEmpty(options.HttpMessageHandlerBuilderActions);
    }

    [Fact]
    public void AddInfrastructureRegistersTheAiLayerOnceForApiAndWorker()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TaskPilot"] = "Server=.;Database=x;Trusted_Connection=True;TrustServerCertificate=True",
            ["RabbitMq:Host"] = "localhost",
            // Since WS2 the secret protector refuses to start outside Development without a key (O7): give it a test key.
            ["Secrets:EncryptionKey"] = Convert.ToBase64String(new byte[32]),
            ["Secrets:KeyId"] = "test-1",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddInfrastructure(configuration);

        Assert.Contains(services, d => d.ServiceType == typeof(ILlmClientFactory));
        Assert.Contains(services, d => d.ServiceType == typeof(IDomainEventHandler<AiProviderConfigChanged>));
    }
}
