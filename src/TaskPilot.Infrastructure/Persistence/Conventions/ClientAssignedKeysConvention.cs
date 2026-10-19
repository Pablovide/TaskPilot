using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

/// <summary>
/// The domain assigns every ID itself. Without this, EF treats a new child with a non-empty Guid key, found
/// through a tracked aggregate's collection, as an existing row and issues an UPDATE instead of an INSERT.
/// </summary>
public sealed class ClientAssignedKeysConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            foreach (var property in entityType.FindPrimaryKey()?.Properties ?? [])
            {
                property.Builder.ValueGenerated(ValueGenerated.Never);
            }
        }
    }
}
