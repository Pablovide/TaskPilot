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
    /// Maps an <see cref="Actor"/> to <c>{columnPrefix}Kind</c> (tinyint) and <c>{columnPrefix}UserId</c>
    /// (uniqueidentifier, FK to identity.Users, NO ACTION), with the CHECK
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
        builder.Property<UserId?>(foreignKey).HasColumnName(userId);
        builder.HasOne<User>().WithMany().HasForeignKey(foreignKey).OnDelete(DeleteBehavior.NoAction);

        var human = (byte)ActorKind.Human;
        var table = builder.Metadata.GetTableName() ?? typeof(TEntity).Name;
        var rule = required
            ? $"([{userId}] IS NOT NULL) = ([{kind}] = {human})"
            : $"([{kind}] IS NULL AND [{userId}] IS NULL) OR (([{userId}] IS NOT NULL) = ([{kind}] = {human}))";
        builder.ToTable(t => t.HasCheckConstraint($"CK_{table}_{columnPrefix}", rule));
        return builder;
    }

    /// <summary>Adds a CHECK limiting a tinyint enum column to the values the enum defines. Call after ToTable.</summary>
    public static EntityTypeBuilder<TEntity> HasEnumCheck<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder,
        string columnName)
        where TEntity : class
        where TEnum : struct, Enum
    {
        var values = Enum.GetValues<TEnum>().Select(v => Convert.ToByte(v, System.Globalization.CultureInfo.InvariantCulture)).Distinct().OrderBy(v => v).ToArray();
        var table = builder.Metadata.GetTableName() ?? typeof(TEntity).Name;
        var rule = typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false)
            ? $"[{columnName}] BETWEEN 0 AND {values.Aggregate(0, (all, v) => all | v)}"
            : $"[{columnName}] IN ({string.Join(", ", values)})";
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
            $"[{columnName}] IN ({string.Join(", ", Score.AllowedValues)})"));
        return builder;
    }
}
