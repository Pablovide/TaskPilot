using Microsoft.EntityFrameworkCore;

namespace TaskPilot.Infrastructure.Persistence.Repositories;

/// <summary>
/// The guard of <c>UpdateAsync</c> for aggregates with a row version (3.6 review 1 R1-06). The row version is a shadow property,
/// so an aggregate read without tracking does not carry it: attaching it would send <c>UPDATE ... WHERE Version IS NULL</c>, which
/// matches no row and reads as a concurrency conflict (the 3.6 M7 class of bug). Callers load the aggregate tracked
/// (<c>GetByIdAsync</c> and the other tracked reads) before they change and update it.
/// </summary>
internal static class DetachedAggregate
{
    public const string Message = "Detached aggregate: load it tracked before updating it.";

    public static void ThrowIfDetached(DbContext context, object aggregate)
    {
        if (context.Entry(aggregate).State == EntityState.Detached)
        {
            throw new InvalidOperationException(Message);
        }
    }
}
