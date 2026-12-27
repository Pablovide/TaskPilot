using LibGit2Sharp;
using Microsoft.Extensions.Logging;
using TaskPilot.Infrastructure.Git.Push;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace TaskPilot.Infrastructure.Git;

/// <summary>The process-wide settings of libgit2, applied once before the first clone.</summary>
internal static class GitRuntime
{
    private static readonly Lock Gate = new();
    private static bool initialized;

    public static void Initialize()
    {
        lock (Gate)
        {
            if (initialized)
            {
                return;
            }

            // No git configuration of the machine applies: it could rewrite the remote (url.insteadOf), set core.hooksPath,
            // add headers or change how TLS is verified. Only the config the clone itself writes is read.
            foreach (var level in new[]
            {
                ConfigurationLevel.ProgramData, ConfigurationLevel.System, ConfigurationLevel.Xdg, ConfigurationLevel.Global,
            })
            {
                GlobalSettings.SetConfigSearchPaths(level, []);
            }

            GlobalSettings.RegisterSmartSubtransport<PinnedHttpsSubtransport>("https");
            GlobalSettings.RegisterSmartSubtransport<PinnedPushSubtransport>(PinnedPushSubtransport.Scheme);
            initialized = true;
        }
    }
}

/// <summary>
/// The startup self-check of the Worker (3.5b G10): loads the native library and logs its version, so a container image that
/// cannot run libgit2 says so when it starts and not at the first sync.
/// </summary>
public sealed partial class GitSelfCheck(ILogger<GitSelfCheck> logger)
{
    private int logged;

    /// <summary>Throws when the native library cannot be loaded. Logs once per process.</summary>
    public void Run()
    {
        if (Interlocked.Exchange(ref logged, 1) != 0)
        {
            return;
        }

        try
        {
            GitRuntime.Initialize();
            LogLoaded(GlobalSettings.Version);
        }
        catch (Exception exception)
        {
            var type = exception.GetType();
            LogNotLoaded(type);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Git library loaded: LibGit2Sharp {Version}")]
    private partial void LogLoaded(LibGit2Sharp.Version version);

    [LoggerMessage(Level = LogLevel.Critical, Message = "The native Git library could not be loaded ({ExceptionType})")]
    private partial void LogNotLoaded(Type exceptionType);
}
