using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

public static class ModelConfigurationBuilderExtensions
{
    /// <summary>
    /// Case-insensitive, accent-sensitive ICU collation (created by <see cref="TaskPilotDbContext"/>): equality, unique indexes
    /// and order ignore case, as under the default SQL Server collation (ADR 0155).
    /// </summary>
    public const string CaseInsensitiveCollation = "case_insensitive";

    /// <summary>
    /// Built-in deterministic ICU root collation: names sort alphabetically whatever the locale of the database, instead of all
    /// upper case before all lower case. Equality stays case-sensitive (ADR 0155).
    /// </summary>
    public const string AlphabeticalCollation = "und-x-icu";

    private static readonly Type[] DomainTypes = typeof(UserId).Assembly.GetTypes();

    /// <summary>Registers every model-wide convention; called once from <see cref="TaskPilotDbContext"/>.</summary>
    public static ModelConfigurationBuilder ApplyTaskPilotConventions(this ModelConfigurationBuilder builder)
    {
        builder.Conventions.Add(_ => new AggregateRootConvention());
        builder.Conventions.Add(_ => new ClientAssignedKeysConvention());

        // DECISION (ADR 0155): millisecond precision, as datetimeoffset(3) had, so stored values round exactly as before:
        // the column type is timestamp(3) with time zone.
        builder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>().HavePrecision(3);
        builder.Properties<Score>().HaveConversion<ScoreConverter>();
        builder.Properties<TaskNumber>().HaveConversion<TaskNumberConverter>();

        foreach (var idType in DomainTypes.Where(IsStronglyTypedId))
        {
            builder.Properties(idType).HaveConversion(typeof(StronglyTypedIdConverter<>).MakeGenericType(idType));
        }

        foreach (var enumType in DomainTypes.Where(t => t.IsEnum))
        {
            builder.Properties(enumType)
                .HaveConversion(typeof(EnumToNumberConverter<,>).MakeGenericType(enumType, typeof(byte)));
        }

        return builder;
    }

    private static bool IsStronglyTypedId(Type type) =>
        type is { IsValueType: true, Namespace: "TaskPilot.Domain.Common.Ids" }
        && type.GetProperty("Value")?.PropertyType == typeof(Guid);
}
