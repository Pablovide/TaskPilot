using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>The startup line of C8, for both hosts. It never fails startup: an unusable provider is a runtime condition.</summary>
public static partial class ClaudeCodeStartupLog
{
    public static async Task LogClaudeCodeCliAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        ILogger? logger = null;
        try
        {
            logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ClaudeCodeStartupLog).FullName!);
            var description = await services.GetRequiredService<ClaudeCodeRuntimeInfo>()
                .DescribeAsync(ProviderKind.ClaudeCodeCli, cancellationToken);
            if (description is null)
            {
                LogMissing(logger);
            }
            else
            {
                LogAvailable(logger, description);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (logger is not null)
            {
                LogMissing(logger);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Description} available")]
    private static partial void LogAvailable(ILogger logger, string description);

    [LoggerMessage(Level = LogLevel.Information, Message = "Claude Code CLI not available")]
    private static partial void LogMissing(ILogger logger);
}
