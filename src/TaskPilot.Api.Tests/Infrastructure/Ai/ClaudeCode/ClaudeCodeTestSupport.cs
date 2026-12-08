using System.Runtime.CompilerServices;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure.Ai.ClaudeCode;
using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Api.Tests.Infrastructure.Ai.ClaudeCode;

internal static class ClaudeCodeTestSupport
{
    /// <summary>A made-up value, shaped like nothing real, so a leak is easy to find.</summary>
    public const string Credential = "test-credential-do-not-leak-7f3a";

    // Read from the source tree: the project file copies no fixture of this folder.
    public static string Fixture(string name, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "Fixtures", "claude-code", name));

    public static ProcessRunResult Run(
        string output = "", int exitCode = 0, string error = "", bool timedOut = false, bool overLimit = false, bool startFailed = false) =>
        new()
        {
            ExitCode = exitCode,
            StandardOutput = output,
            StandardError = error,
            Duration = TimeSpan.FromMilliseconds(5),
            TimedOut = timedOut,
            OutputLimitExceeded = overLimit,
            StartFailed = startFailed,
        };

    public static AiProviderConfig Config(
        string secret = "cipher-1", CredentialKind kind = CredentialKind.OAuthToken, string model = "haiku", decimal? maxUsd = null) =>
        AiProviderConfig.Configure(
            ProviderKind.ClaudeCodeCli, model, null, EncryptedSecret.Create(secret).Value, 1000, new UserId(Guid.NewGuid()), Role.Admin,
            DateTimeOffset.UnixEpoch, kind, maxUsd).Value;
}

internal sealed class FakeProcessRunner(Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> handler) : IProcessRunner
{
    private int _calls;

    public FakeProcessRunner(ProcessRunResult result)
        : this((_, _) => Task.FromResult(result))
    {
    }

    public int Calls => _calls;

    public ProcessRunRequest? Last { get; private set; }

    public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        Last = request;
        return handler(request, cancellationToken);
    }
}

internal sealed class FakeProtector : ISecretProtector
{
    public Result<EncryptedSecret> Protect(string plaintext) => EncryptedSecret.Create(plaintext);

    public Result<string> Unprotect(EncryptedSecret secret) => Result.Success(ClaudeCodeTestSupport.Credential);
}

/// <summary>A client over a fake runner, with its own work root that is removed afterwards.</summary>
internal sealed class ClientHarness : IDisposable
{
    private readonly SemaphoreSlim _slots;

    public ClientHarness(FakeProcessRunner runner, int concurrency = 2)
    {
        _slots = new SemaphoreSlim(concurrency, concurrency);
        Runner = runner;
        Client = new ClaudeCodeLlmClient(
            "haiku", ClaudeCodeTestSupport.Credential, CredentialKind.OAuthToken, null,
            new ClaudeCodeOptions { WorkRoot = Root }, runner, _slots, isDevelopment: true, Logger);
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "taskpilot-cc-tests", Guid.NewGuid().ToString("N"));

    public FakeProcessRunner Runner { get; }

    public CapturingLogger<ClaudeCodeLlmClient> Logger { get; } = new();

    public ClaudeCodeLlmClient Client { get; }

    public Task<LlmResult<ConnectionProbeOutput>> CallAsync(CancellationToken cancellationToken = default) =>
        Client.CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), cancellationToken);

    public void Dispose()
    {
        _slots.Dispose();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
