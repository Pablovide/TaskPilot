using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Api.Tests.Infrastructure.Ai.ClaudeCode;

/// <summary>Skipped when no <c>sh</c> is found (A7).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ShFactAttribute : FactAttribute
{
    public static readonly string? Sh = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Append(@"C:\Program Files\Git\usr\bin")
        .Select(directory => Path.Combine(directory, OperatingSystem.IsWindows() ? "sh.exe" : "sh"))
        .FirstOrDefault(File.Exists);

    public ShFactAttribute()
    {
        if (Sh is null)
        {
            Skip = "No sh found (Windows without Git Bash).";
        }
    }
}

public sealed class ProcessRunnerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("taskpilot-runner-").FullName;

    private readonly ProcessRunner _runner = new() { StopGrace = TimeSpan.FromMilliseconds(200) };

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A just-killed process can still hold the folder on Windows.
        }
    }

    private ProcessRunRequest Script(string body, string input = "", int timeoutSeconds = 30, int maxBytes = 100_000)
    {
        File.WriteAllText(Path.Combine(_folder, "script.sh"), body.ReplaceLineEndings("\n"));
        var sh = ShFactAttribute.Sh!;
        return new ProcessRunRequest
        {
            FileName = sh,
            Arguments = ["script.sh"],
            // Git's sh keeps its tools next to itself.
            Environment = new Dictionary<string, string>
            {
                ["PATH"] = string.Join(Path.PathSeparator, Path.GetDirectoryName(sh), "/usr/bin", "/bin"),
                ["GIVEN"] = "yes",
            },
            WorkingDirectory = _folder,
            StandardInput = input,
            Timeout = TimeSpan.FromSeconds(timeoutSeconds),
            MaxOutputBytes = maxBytes,
        };
    }

    [ShFact]
    public async Task ProcessRunnerEchoesStdin()
    {
        var input = "héllo ✓\n" + new string('x', 200_000);

        var result = await _runner.RunAsync(Script("cat", input, maxBytes: 1_000_000), CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(input, result.StandardOutput);
    }

    [ShFact]
    public async Task ProcessRunnerReturnsExitCode()
    {
        var result = await _runner.RunAsync(Script("echo oops >&2\nexit 7"), CancellationToken.None);

        Assert.Equal(7, result.ExitCode);
        Assert.Equal("oops\n", result.StandardError);
        Assert.False(result.TimedOut);
        Assert.False(result.StartFailed);
    }

    [ShFact]
    public async Task ProcessRunnerKillsOnTimeout()
    {
        var result = await _runner.RunAsync(Script("sleep 30", timeoutSeconds: 1), CancellationToken.None);

        Assert.True(result.TimedOut);
        Assert.True(result.Duration < TimeSpan.FromSeconds(15));
    }

    [ShFact]
    public async Task ProcessRunnerKillsTreeOnCancellation()
    {
        var ready = Path.Combine(_folder, "ready");
        var survived = Path.Combine(_folder, "survived");
        using var cancellation = new CancellationTokenSource();

        var run = _runner.RunAsync(Script("(sleep 4; echo x > survived) &\necho x > ready\nwait"), cancellation.Token);
        for (var i = 0; i < 200 && !File.Exists(ready); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(File.Exists(ready));
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        await Task.Delay(TimeSpan.FromSeconds(5));
        Assert.False(File.Exists(survived));
    }

    [ShFact]
    public async Task ProcessRunnerCapsOutput()
    {
        var result = await _runner.RunAsync(Script("while :; do echo 0123456789; done", maxBytes: 1000), CancellationToken.None);

        Assert.True(result.OutputLimitExceeded);
        Assert.False(result.TimedOut);
        Assert.True(result.StandardOutput.Length <= 1000);
    }

    [ShFact]
    public async Task ProcessRunnerUsesOnlyGivenEnvironment()
    {
        // USERPROFILE / USER exist in the test host and must not reach the child.
        Environment.SetEnvironmentVariable("TASKPILOT_RUNNER_CANARY", "leaked");
        try
        {
            var result = await _runner.RunAsync(
                Script("echo \"[$GIVEN][$TASKPILOT_RUNNER_CANARY]\""), CancellationToken.None);

            Assert.Equal("[yes][]\n", result.StandardOutput);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TASKPILOT_RUNNER_CANARY", null);
        }
    }

    [Fact]
    public async Task ProcessRunnerMissingExecutableIsStartFailed()
    {
        var request = new ProcessRunRequest
        {
            FileName = Path.Combine(_folder, "no-such-claude"),
            Arguments = [],
            Environment = new Dictionary<string, string>(),
            WorkingDirectory = _folder,
            StandardInput = string.Empty,
            Timeout = TimeSpan.FromSeconds(5),
            MaxOutputBytes = 100,
        };

        var result = await _runner.RunAsync(request, CancellationToken.None);

        Assert.True(result.StartFailed);
    }
}
