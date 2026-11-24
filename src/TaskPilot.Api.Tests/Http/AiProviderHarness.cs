using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Text.Json.Serialization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Controllers.Admin;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure.Secrets;

namespace TaskPilot.Api.Tests.Http;

/// <summary>
/// The three AI provider operations through the real MVC pipeline: a Kestrel host on a loopback port with the production
/// <c>AddTaskPilotAuth</c> / <c>UseTaskPilotAuth</c> (JWT, AdminOnly policy, limiter, problem handlers), the real controllers, the
/// real admin services and the real AES-GCM protector. Only persistence (in memory) and the LLM client (scripted) are fakes.
/// </summary>
internal sealed class AiProviderHarness : IAsyncDisposable
{
    public const string Issuer = "taskpilot-test";
    public const string Audience = "taskpilot-test-web";
    public const string SigningKey = "0123456789abcdef0123456789abcdef-test-only";

    private readonly WebApplication _app;

    private AiProviderHarness(WebApplication app, HttpClient client, InMemoryConfigRepository repository, ScriptedClient llm, FakeUow uow, AesGcmSecretProtector protector)
    {
        _app = app;
        Client = client;
        Repository = repository;
        Llm = llm;
        Uow = uow;
        Protector = protector;
    }

    public HttpClient Client { get; }

    public InMemoryConfigRepository Repository { get; }

    public ScriptedClient Llm { get; }

    public FakeUow Uow { get; }

    public AesGcmSecretProtector Protector { get; }

    public static async Task<AiProviderHarness> StartAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var config = new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = Issuer,
            ["Jwt:Audience"] = Audience,
            ["Jwt:SigningKey"] = SigningKey,
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            config[key] = value;
        }

        builder.Configuration.AddInMemoryCollection(config);

        var repository = new InMemoryConfigRepository();
        var llm = new ScriptedClient();
        var uow = new FakeUow();
        var protector = new AesGcmSecretProtector("test-key", RandomNumberGenerator.GetBytes(32));
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(AiProviderController).Assembly)
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ValidationProblemFactory.Create)
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddSingleton(repository);
        builder.Services.AddSingleton<IAiProviderConfigRepository>(repository);
        builder.Services.AddSingleton(uow);
        builder.Services.AddSingleton<IOptimisticUnitOfWork>(uow);
        builder.Services.AddSingleton<ISecretProtector>(protector);
        builder.Services.AddSingleton(llm);
        builder.Services.AddSingleton<ILlmClientFactory>(new FactoryOf(llm));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<AiProviderQueries>();
        builder.Services.AddScoped<AiProviderCommands>();
        builder.Services.AddScoped<AiProviderTester>();
        builder.Services.AddTaskPilotAuth(builder.Configuration);
        foreach (var hosted in builder.Services.Where(d => d.ServiceType == typeof(IHostedService)).ToList())
        {
            builder.Services.Remove(hosted); // BootstrapHostedService needs the database
        }

        var app = builder.Build();
        app.UseTaskPilotAuth();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) };
        return new AiProviderHarness(app, client, repository, llm, uow, protector);
    }

    public static string Token(Guid userId, string role)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString(), ["role"] = role },
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static HttpRequestMessage Request(HttpMethod method, string path, string? token, string? json = null)
    {
        var request = new HttpRequestMessage(method, "/api/v1/" + path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return request;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private sealed class FactoryOf(ILlmClient client) : ILlmClientFactory
    {
        public ILlmClient Create(AiProviderConfig configuration) => client;
    }

    internal sealed class InMemoryConfigRepository : IAiProviderConfigRepository
    {
        public AiProviderConfig? Stored { get; set; }

        public Task<AiProviderConfig?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Stored);

        public Task AddAsync(AiProviderConfig config, CancellationToken cancellationToken = default)
        {
            Stored = config;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(AiProviderConfig config, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    internal sealed class FakeUow : IOptimisticUnitOfWork
    {
        public int Saves { get; private set; }

        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
            where TId : notnull => 1;

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);

        public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
            where TId : notnull => SaveCheckedAsync(cancellationToken);

        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.FromResult(Result.Success());
        }

        public void DiscardChanges()
        {
        }
    }

    internal sealed class ScriptedClient : ILlmClient
    {
        public Func<LlmResult<ConnectionProbeOutput>> Answer { get; set; } = () =>
            LlmResult.Success(new LlmCompletion<ConnectionProbeOutput>(new ConnectionProbeOutput(true), "{\"ok\":true}", TokenUsage.Zero, "m"));

        public int Calls { get; private set; }

        public Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult((LlmResult<T>)(object)Answer());
        }
    }
}
