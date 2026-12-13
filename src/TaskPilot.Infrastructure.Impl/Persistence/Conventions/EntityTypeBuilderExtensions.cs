using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

/// <summary>Mapping helpers shared by every module so the P3 conventions are applied identically.</summary>
public static class EntityTypeBuilderExtensions
{
    /// <summary>
    /// Maps an <see cref="Actor"/> to <c>{columnPrefix}Kind</c> (smallint) and <c>{columnPrefix}UserId</c>
    /// (uuid, FK to identity.Users, NO ACTION; required actors only, see the DECISION below), with the CHECK
    /// "UserId IS NOT NULL exactly when Kind = Human". An optional actor makes both columns nullable and
    /// allows both to be NULL together. Call after ToTable.
    /// </summary>
    public static EntityTypeBuilder<TEntity> HasActor<TEntity>(
        this EntityTypeBuilder<TEntity> builder,
        Expression<Func<TEntity, Actor?>> actor,
        string columnPrefix,
        bool required = true)
        where TEntity : class
    {
        var kind = $"{columnPrefix}Kind";
        var userId = $"{columnPrefix}UserId";
        var foreignKey = $"{columnPrefix}UserIdFk";

        builder.ComplexProperty(actor, complex =>
        {
            complex.IsRequired(required);
            complex.Property(a => a.Kind).HasColumnName(kind);
            complex.Property(a => a.UserId).HasColumnName(userId);
        });

        // The FK shadow property shares the column with Actor.UserId: a complex-type column cannot carry an FK itself.
        // DECISION: an OPTIONAL actor gets no FK here. EF Core 10.0.13 throws a NullReferenceException in AcceptChanges
        // after inserting an entity whose optional complex property shares its column with a shadow FK property. The FK
        // and its index for such a column are added by hand to the InitialPostgres migration (see docs/db/schema.md).
        if (required)
        {
            builder.Property<UserId?>(foreignKey).HasColumnName(userId);
            builder.HasOne<User>().WithMany().HasForeignKey(foreignKey).OnDelete(DeleteBehavior.NoAction);
        }

        var human = (byte)ActorKind.Human;
        var table = builder.Metadata.GetTableName() ?? typeof(TEntity).Name;
        var consistent = $"(\"{kind}\" = {human} AND \"{userId}\" IS NOT NULL) OR (\"{kind}\" <> {human} AND \"{userId}\" IS NULL)";
        var rule = required ? consistent : $"(\"{kind}\" IS NULL AND \"{userId}\" IS NULL) OR {consistent}";
        builder.ToTable(t => t.HasCheckConstraint($"CK_{table}_{columnPrefix}", rule));
        return builder;
    }

    /// <summary>Adds a CHECK limiting a smallint enum column to the values the enum defines. Call after ToTable.</summary>
    public static EntityTypeBuilder<TEntity> HasEnumCheck<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder,
        string columnName)
        where TEntity : class
        where TEnum : struct, Enum
    {
        var values = Enum.GetValues<TEnum>().Select(v => Convert.ToByte(v, System.Globalization.CultureInfo.InvariantCulture)).Distinct().OrderBy(v => v).ToArray();
        var table = builder.Metadata.GetTableName() ?? typeof(TEntity).Name;
        var rule = typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false)
            ? $"\"{columnName}\" BETWEEN 0 AND {values.Aggregate(0, (all, v) => all | v)}"
            : $"\"{columnName}\" IN ({string.Join(", ", values)})";
        builder.ToTable(t => t.HasCheckConstraint($"CK_{table}_{columnName}", rule));
        return builder;
    }

    /// <summary>Adds a CHECK limiting a score column to the values the domain allows. Call after ToTable.</summary>
    public static EntityTypeBuilder<TEntity> HasScoreCheck<TEntity>(
        this EntityTypeBuilder<TEntity> builder,
        string columnName)
        where TEntity : class
    {
        var table = builder.Metadata.GetTableName() ?? typeof(TEntity).Name;
        builder.ToTable(t => t.HasCheckConstraint(
            $"CK_{table}_{columnName}",
            $"\"{columnName}\" IN ({string.Join(", ", Score.AllowedValues)})"));
        return builder;
    }
}
