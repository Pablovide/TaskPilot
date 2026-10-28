using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Agents;

internal sealed class AiProviderConfigRepository(TaskPilotDbContext context) : IAiProviderConfigRepository
{
    public Task<AiProviderConfig?> GetAsync(CancellationToken cancellationToken = default) =>
        context.Set<AiProviderConfig>().SingleOrDefaultAsync(cancellationToken);

    public async Task AddAsync(AiProviderConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        await context.Set<AiProviderConfig>().AddAsync(config, cancellationToken);
    }

    // DECISION: a config loaded through GetAsync is already tracked and change detection finds its edits; only a
    // detached instance is attached (as Modified).
    public Task UpdateAsync(AiProviderConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (context.Entry(config).State == EntityState.Detached)
        {
            context.Set<AiProviderConfig>().Update(config);
        }

        return Task.CompletedTask;
    }
}
