using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure.Ai;
using TaskPilot.Infrastructure.Ai.ClaudeCode;
using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Api.Tests.Infrastructure.Ai.ClaudeCode;

public class ClaudeCodeLlmClientTests
{
    private static FakeProcessRunner Returns(ProcessRunResult result) => new(result);

    private static ProcessRunResult Success() =>
        ClaudeCodeTestSupport.Run(ClaudeCodeTestSupport.Fixture("success-structured.synth.json"));

    // Asserts the three directories exist while the process runs, then hands over to the outcome of the test.
    private static FakeProcessRunner Inspecting(Func<Task<ProcessRunResult>> outcome) => new((request, _) =>
    {
        Assert.True(Directory.Exists(request.WorkingDirectory));
        Assert.Empty(Directory.EnumerateFileSystemEntries(request.WorkingDirectory));
        Assert.True(Directory.Exists(request.Environment["HOME"]));
        Assert.True(Directory.Exists(request.Environment["CLAUDE_CONFIG_DIR"]));
        File.WriteAllText(Path.Combine(request.Environment["CLAUDE_CONFIG_DIR"], "state.json"), "{}");
        return outcome();
    });

    [Fact]
    public async Task ClientOversizedOutputIsInvalidOutput()
    {
        using var harness = new ClientHarness(Returns(ClaudeCodeTestSupport.Run("{\"trunc", exitCode: -1, overLimit: true)));

        var result = await harness.CallAsync();

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.Equal(ClaudeCodeOptions.DefaultMaxOutputBytes, harness.Runner.Last!.MaxOutputBytes);
    }

    [Fact]
    public async Task ClientTimeoutIsTimedOutFailure()
    {
        using var harness = new ClientHarness(Returns(ClaudeCodeTestSupport.Run(exitCode: -1, timedOut: true)));
        var request = AiTestSupport.ProbeRequest() with { Timeout = TimeSpan.FromSeconds(7) };

        var result = await harness.Client.CompleteAsync<ConnectionProbeOutput>(request, CancellationToken.None);

        Assert.True(result.Failure.IsTimeout);
        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
        Assert.Equal(TimeSpan.FromSeconds(7), harness.Runner.Last!.Timeout);
    }

    [Fact]
    public async Task ClientCancellationThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var harness = new ClientHarness(new FakeProcessRunner(async (_, token) =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
            return Success();
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.CallAsync(cancellation.Token));
    }

    [Fact]
    public async Task ClientStartFailedIsProviderNotInstalled()
    {
        using var harness = new ClientHarness(Returns(ClaudeCodeTestSupport.Run(exitCode: -1, startFailed: true)));

        Assert.Equal(LlmErrors.ProviderNotInstalled, (await harness.CallAsync()).Error);
    }

    [Fact]
    public async Task ClientLimitsConcurrency()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = 0;
        var peak = 0;
        using var harness = new ClientHarness(
            new FakeProcessRunner(async (_, _) =>
            {
                var now = Interlocked.Increment(ref running);
                InterlockedMax(ref peak, now);
                await release.Task;
                Interlocked.Decrement(ref running);
                return Success();
            }),
            concurrency: 2);

        var calls = Enumerable.Range(0, 5).Select(_ => harness.CallAsync()).ToList();
        var started = harness.Runner.Calls;
        release.SetResult();
        var results = await Task.WhenAll(calls);

        Assert.Equal(2, started);
        Assert.Equal(2, peak);
        Assert.All(results, r => Assert.True(r.IsSuccess));

        static void InterlockedMax(ref int target, int value)
        {
            int current;
            while (value > (current = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, current) != current)
            {
            }
        }
    }

    [Fact]
    public async Task ClientDeletesTempDirectoriesOnSuccess()
    {
        using var harness = new ClientHarness(Inspecting(() => Task.FromResult(Success())));

        Assert.True((await harness.CallAsync()).IsSuccess);
        Assert.Empty(Directory.EnumerateFileSystemEntries(harness.Root));
    }

    [Fact]
    public async Task ClientDeletesTempDirectoriesOnFailure()
    {
        using var harness = new ClientHarness(Inspecting(() => throw new InvalidOperationException("boom")));

        Assert.Equal(LlmErrors.ProviderUnavailable, (await harness.CallAsync()).Error);
        Assert.Empty(Directory.EnumerateFileSystemEntries(harness.Root));
    }

    [Fact]
    public async Task ClientDeletesTempDirectoriesOnCancellation()
    {
        using var harness = new ClientHarness(Inspecting(() => throw new OperationCanceledException()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.CallAsync());
        Assert.Empty(Directory.EnumerateFileSystemEntries(harness.Root));
    }

    [Fact]
    public async Task ClientNeverLogsTheCredential()
    {
        const string Secret = ClaudeCodeTestSupport.Credential;
        using var harness = new ClientHarness(Returns(ClaudeCodeTestSupport.Run($"echo {Secret}", 1, $"bad token {Secret}")));

        await harness.CallAsync();

        Assert.Contains(harness.Logger.Entries, e => e.Message.Contains("bad token *****", StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Message.Contains(Secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClientFailureTextNeverContainsTheCredential()
    {
        const string Secret = ClaudeCodeTestSupport.Credential;
        using var invalid = new ClientHarness(Returns(ClaudeCodeTestSupport.Run($"{{\"result\":\"leak {Secret}\"}}")));
        using var thrown = new ClientHarness(new FakeProcessRunner((_, _) => throw new InvalidOperationException(Secret)));

        var first = await invalid.CallAsync();
        var second = await thrown.CallAsync();

        Assert.Equal("leak *****", first.Failure.RawText);
        Assert.DoesNotContain(Secret, first.Failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, second.Failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(thrown.Logger.Entries, e => e.Message.Contains(Secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClientReturnsUsageAndCostOnInvalidOutput()
    {
        using var harness = new ClientHarness(Returns(
            ClaudeCodeTestSupport.Run(ClaudeCodeTestSupport.Fixture("success-schema-violation.synth.json"))));

        var failure = (await harness.CallAsync()).Failure;

        Assert.Equal(1000, failure.Usage!.Input);
        Assert.Equal(0.002m, failure.ReportedCostUsd);
        Assert.Equal("haiku", failure.Model);
    }

    private static LlmClientFactory Factory()
    {
        var claudeCode = new ClaudeCodeClientFactory(
            Options.Create(new ClaudeCodeOptions()), Returns(Success()), new FakeProtector(), NullLoggerFactory.Instance, false);
        return new LlmClientFactory(
            new FakeHttpClientFactory(_ => throw new InvalidOperationException("no network")),
            Options.Create(new AiOllamaOptions()), NullLoggerFactory.Instance, claudeCode);
    }

    [Fact]
    public async Task FactoryUndecryptableCredentialLogsWarningWithCodeOnlyAndFailsAuthentication()
    {
        var logger = new CapturingLogger<ClaudeCodeClientFactory>();
        var claudeCode = new ClaudeCodeClientFactory(
            Options.Create(new ClaudeCodeOptions()), Returns(Success()), new UndecryptableProtector(), new SingleLoggerFactory(logger),
            false);

        var client = claudeCode.Create(ClaudeCodeTestSupport.Config());
        var result = await client.CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.AuthenticationFailed, result.Failure!.Error);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("Secrets.TestUndecryptable", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClaudeCodeTestSupport.Credential, entry.Message, StringComparison.Ordinal);
    }

    private sealed class UndecryptableProtector : ISecretProtector
    {
        public Result<EncryptedSecret> Protect(string plaintext) => EncryptedSecret.Create(plaintext);

        public Result<string> Unprotect(EncryptedSecret secret) =>
            Result.Failure<string>(DomainError.Failure("Secrets.TestUndecryptable", "cannot decrypt"));
    }

    private sealed class SingleLoggerFactory(ILogger logger) : ILoggerFactory
    {
        public void AddProvider(ILoggerProvider provider)
        {
        }

        public ILogger CreateLogger(string categoryName) => logger;

        public void Dispose()
        {
        }
    }

    [Fact]
    public void FactoryReturnsClaudeCodeClientForClaudeCodeCli()
    {
        var factory = Factory();

        var first = factory.Create(ClaudeCodeTestSupport.Config());

        Assert.IsType<ClaudeCodeLlmClient>(first);
        Assert.Same(first, factory.Create(ClaudeCodeTestSupport.Config()));
        Assert.NotSame(first, factory.Create(ClaudeCodeTestSupport.Config(maxUsd: 1m)));
        Assert.NotSame(first, factory.Create(ClaudeCodeTestSupport.Config(model: "opus")));
    }

    [Fact]
    public void FactoryCacheKeyChangesWithCredential()
    {
        var factory = Factory();

        Assert.NotSame(
            factory.Create(ClaudeCodeTestSupport.Config("cipher-1")), factory.Create(ClaudeCodeTestSupport.Config("cipher-2")));
        Assert.Equal(2, factory.CacheCount);
    }

    [Fact]
    public void FactoryCacheKeyChangesWithCredentialKind()
    {
        var factory = Factory();

        Assert.NotSame(
            factory.Create(ClaudeCodeTestSupport.Config(kind: CredentialKind.OAuthToken)),
            factory.Create(ClaudeCodeTestSupport.Config(kind: CredentialKind.ApiKey)));
        Assert.Equal(2, factory.CacheCount);
    }

    [Fact]
    public async Task FactoryCommercialStillNotSupportedYet()
    {
        var client = Factory().Create(AiTestSupport.Config(ProviderKind.Commercial, endpoint: null));

        var result = await client.CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.ProviderNotSupportedYet, result.Error);
    }

    [Fact]
    public void RegistrationGivesTheLlmFactoryTheClaudeCodeProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:ClaudeCode:MaxTurns"] = "5" }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISecretProtector, FakeProtector>();
        services.AddAi(configuration).AddClaudeCode(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<ClaudeCodeLlmClient>(provider.GetRequiredService<ILlmClientFactory>().Create(ClaudeCodeTestSupport.Config()));
        Assert.IsType<ClaudeCodeRuntimeInfo>(provider.GetRequiredService<IAiProviderRuntimeInfo>());
        Assert.IsType<ProcessRunner>(provider.GetRequiredService<IProcessRunner>());
        Assert.Equal(5, provider.GetRequiredService<IOptions<ClaudeCodeOptions>>().Value.Turns);
    }

    [Fact]
    public async Task RuntimeInfoDescribesClaudeCodeVersionAndCachesIt()
    {
        var runner = Returns(ClaudeCodeTestSupport.Run("2.1.339 (Claude Code)\n"));
        var root = Path.Combine(Path.GetTempPath(), "taskpilot-cc-tests", Guid.NewGuid().ToString("N"));
        var info = new ClaudeCodeRuntimeInfo(Options.Create(new ClaudeCodeOptions { WorkRoot = root }), runner);

        var first = await info.DescribeAsync(ProviderKind.ClaudeCodeCli, CancellationToken.None);
        var second = await info.DescribeAsync(ProviderKind.ClaudeCodeCli, CancellationToken.None);

        Assert.Equal("Claude Code CLI 2.1.339", first);
        Assert.Equal(first, second);
        Assert.Equal(1, runner.Calls);
        Assert.Equal(["--version"], runner.Last!.Arguments);
        Assert.False(runner.Last.Environment.ContainsKey("ANTHROPIC_API_KEY"));
        Assert.False(runner.Last.Environment.ContainsKey("CLAUDE_CODE_OAUTH_TOKEN"));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task RuntimeInfoNullForOllama()
    {
        var runner = Returns(ClaudeCodeTestSupport.Run("2.1.339"));
        var info = new ClaudeCodeRuntimeInfo(Options.Create(new ClaudeCodeOptions()), runner);

        Assert.Null(await info.DescribeAsync(ProviderKind.Ollama, CancellationToken.None));
        Assert.Equal(0, runner.Calls);
    }
}
