using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

/// <summary>
/// Every aggregate root gets the optimistic concurrency token (shadow property "Version", mapped to the
/// PostgreSQL system column xmin, ADR 0154) and
/// never persists its transient domain events.
/// </summary>
public sealed class AggregateRootConvention : IEntityTypeAddedConvention
{
    public const string VersionPropertyName = "Version";

    public void ProcessEntityTypeAdded(
        IConventionEntityTypeBuilder entityTypeBuilder,
        IConventionContext<IConventionEntityTypeBuilder> context)
    {
        if (!IsAggregateRoot(entityTypeBuilder.Metadata.ClrType))
        {
            return;
        }

        entityTypeBuilder.Ignore(nameof(AggregateRoot<Guid>.DomainEvents));
        // A uint concurrency token generated on add or update is what Npgsql maps to xmin (what IsRowVersion() sets).
        entityTypeBuilder.Property(typeof(uint), VersionPropertyName)
            ?.IsConcurrencyToken(true)
            ?.ValueGenerated(ValueGenerated.OnAddOrUpdate);
    }

    public static bool IsAggregateRoot(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(AggregateRoot<>))
            {
                return true;
            }
        }

        return false;
    }
}
