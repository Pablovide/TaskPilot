namespace TaskPilot.Domain.Agents.Providers;

/// <summary>What the server can say about the runtime behind a provider kind (ADR 0145).</summary>
public interface IAiProviderRuntimeInfo
{
    /// <summary>A short, sanitized description (for example "Claude Code CLI 2.1.339"); null when there is nothing to say.</summary>
    Task<string?> DescribeAsync(ProviderKind kind, CancellationToken ct);
}
