using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace TaskPilot.Infrastructure.Processes;

/// <summary>
/// The one place that starts a child process (ADR 0146). No shell, a replaced environment, capped capture, and a stop sequence of
/// SIGINT, SIGTERM and kill on cancellation.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private const int SigInt = 2;
    private const int SigKill = 9;
    private const int SigTerm = 15;

    // DECISION: a child that survives its parent and keeps a pipe open must not hang the call; the output read so far is used.
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(2);

    /// <summary>The wait after each signal before the next one (C3). Settable so a test does not wait.</summary>
    internal TimeSpan StopGrace { get; init; } = TimeSpan.FromSeconds(5);

    public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var start = new ProcessStartInfo
        {
            FileName = request.FileName,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var (name, value) in request.Environment)
        {
            start.Environment[name] = value;
        }

        var watch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            return new ProcessRunResult
            {
                ExitCode = -1,
                StandardOutput = string.Empty,
                StandardError = string.Empty,
                Duration = watch.Elapsed,
                StartFailed = true,
            };
        }

        var capture = new Capture(request.MaxOutputBytes);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(request.Timeout);
        using var overflow = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);

        using var output = new MemoryStream();
        using var error = new MemoryStream();
        var readers = Task.WhenAll(
            capture.ReadAsync(process.StandardOutput.BaseStream, output, overflow),
            capture.ReadAsync(process.StandardError.BaseStream, error, overflow));
        var writer = WriteAsync(process, request.StandardInput, overflow.Token);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(overflow.Token);
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                await StopAsync(process);
                await DrainAsync(readers, writer);
                throw new OperationCanceledException(cancellationToken);
            }

            timedOut = !capture.Exceeded;
            Kill(process);
            await WaitAsync(process, DrainLimit);
        }

        await DrainAsync(readers, writer);
        cancellationToken.ThrowIfCancellationRequested();

        return new ProcessRunResult
        {
            ExitCode = process.HasExited ? process.ExitCode : -1,
            StandardOutput = capture.Text(output),
            StandardError = capture.Text(error),
            Duration = watch.Elapsed,
            TimedOut = timedOut,
            OutputLimitExceeded = capture.Exceeded,
        };
    }

    private static async Task WriteAsync(Process process, string input, CancellationToken cancellationToken)
    {
        try
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
            process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The process ended or was stopped without reading all of its input; its exit code tells the story.
        }
    }

    private static async Task DrainAsync(Task readers, Task writer)
    {
        try
        {
            await Task.WhenAll(readers, writer).WaitAsync(DrainLimit);
        }
        catch (TimeoutException)
        {
            // See DrainLimit.
        }
    }

    private static async Task WaitAsync(Process process, TimeSpan limit)
    {
        try
        {
            await process.WaitForExitAsync().WaitAsync(limit);
        }
        catch (TimeoutException)
        {
            // The next step of the stop sequence follows.
        }
    }

    private async Task StopAsync(Process process)
    {
        // The containers are Linux; anywhere else the tree kill is the whole sequence.
        if (!OperatingSystem.IsLinux())
        {
            Kill(process);
            await WaitAsync(process, DrainLimit);
            return;
        }

        // Taken before any signal: once the parent is gone its children are re-parented and no longer found through it.
        var descendants = Descendants(process.Id);
        foreach (var signal in (int[])[SigInt, SigTerm])
        {
            if (process.HasExited)
            {
                break;
            }

            _ = SendSignal(process.Id, signal);
            await WaitAsync(process, StopGrace);
        }

        Kill(process);
        foreach (var id in descendants)
        {
            _ = SendSignal(id, SigKill);
        }

        await WaitAsync(process, DrainLimit);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or AggregateException)
        {
            // Already gone.
        }
    }

    private static List<int> Descendants(int root)
    {
        var found = new List<int>();
        var children = new Dictionary<int, List<int>>();
        foreach (var directory in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                continue;
            }

            try
            {
                // "pid (name) state ppid ...": the name may hold spaces, so read after the last parenthesis.
                var stat = File.ReadAllText(Path.Combine(directory, "stat"));
                var fields = stat[(stat.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var parent = int.Parse(fields[1], CultureInfo.InvariantCulture);
                if (!children.TryGetValue(parent, out var list))
                {
                    children[parent] = list = [];
                }

                list.Add(id);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The process ended while being listed.
            }
        }

        var pending = new Queue<int>([root]);
        while (pending.TryDequeue(out var current))
        {
            foreach (var child in children.GetValueOrDefault(current) ?? [])
            {
                found.Add(child);
                pending.Enqueue(child);
            }
        }

        return found;
    }

    [DllImport("libc.so.6", EntryPoint = "kill")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int SendSignal(int processId, int signal);

    /// <summary>One byte budget shared by stdout and stderr.</summary>
    private sealed class Capture(int limit)
    {
        private readonly Lock _gate = new();
        private int _used;

        public bool Exceeded { get; private set; }

        public async Task ReadAsync(Stream source, MemoryStream target, CancellationTokenSource overflow)
        {
            var buffer = new byte[16 * 1024];
            try
            {
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    lock (_gate)
                    {
                        var take = Math.Min(read, limit - _used);
                        target.Write(buffer, 0, take);
                        _used += take;
                        Exceeded |= take < read;
                    }

                    if (Exceeded)
                    {
                        await overflow.CancelAsync();
                        return;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException)
            {
                // The pipe was torn down with the process.
            }
        }

        public string Text(MemoryStream stream)
        {
            lock (_gate)
            {
                return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
            }
        }
    }
}
