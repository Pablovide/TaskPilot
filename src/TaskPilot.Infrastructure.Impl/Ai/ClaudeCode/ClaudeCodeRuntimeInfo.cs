using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>"Claude Code CLI &lt;version&gt;" from <c>claude --version</c> (A12). No credential is given to that process.</summary>
// DECISION: only a successful answer is cached, so a CLI installed or repaired later is found without a restart.
public sealed partial class ClaudeCodeRuntimeInfo(IOptions<ClaudeCodeOptions> options, IProcessRunner runner) : IAiProviderRuntimeInfo
{
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(10);

    private string? _description;

    public async Task<string?> DescribeAsync(ProviderKind kind, CancellationToken ct)
    {
        if (kind != ProviderKind.ClaudeCodeCli)
        {
            return null;
        }

        if (_description is not null)
        {
            return _description;
        }

        try
        {
            using var directory = ClaudeCodeWorkDirectory.Create(options.Value.Root);
            var run = await runner.RunAsync(
                new ProcessRunRequest
                {
                    FileName = options.Value.Executable,
                    Arguments = ["--version"],
                    Environment = ClaudeCodeEnvironmentBuilder.Build(
                        directory.Home, directory.Config, null, CredentialKind.ApiKey, Environment.GetEnvironmentVariable),
                    WorkingDirectory = directory.Work,
                    StandardInput = string.Empty,
                    Timeout = VersionTimeout,
                    MaxOutputBytes = 4096,
                },
                ct);

            // Only the version number is kept: nothing else the process printed reaches a response or a log.
            var version = Version().Match(run.StandardOutput);
            if (run is { StartFailed: false, TimedOut: false, ExitCode: 0 } && version.Success)
            {
                _description = $"Claude Code CLI {version.Value}";
            }
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            return null;
        }

        return _description;
    }

    [GeneratedRegex(@"\d{1,5}\.\d{1,5}\.\d{1,5}")]
    private static partial Regex Version();
}
