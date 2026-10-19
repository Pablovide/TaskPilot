namespace TaskPilot.Domain.Agents.Providers;

public interface IAiProviderConfigRepository
{
    /// <summary>Gets the single installation-wide configuration, or null when it was never configured.</summary>
    Task<AiProviderConfig?> GetAsync(CancellationToken cancellationToken = default);

    Task AddAsync(AiProviderConfig config, CancellationToken cancellationToken = default);

    Task UpdateAsync(AiProviderConfig config, CancellationToken cancellationToken = default);
}
