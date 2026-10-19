using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

public static class ModelConfigurationBuilderExtensions
{
    private static readonly Type[] DomainTypes = typeof(UserId).Assembly.GetTypes();

    /// <summary>Registers every model-wide convention; called once from <see cref="TaskPilotDbContext"/>.</summary>
    public static ModelConfigurationBuilder ApplyTaskPilotConventions(this ModelConfigurationBuilder builder)
    {
        builder.Conventions.Add(_ => new AggregateRootConvention());
        builder.Conventions.Add(_ => new ClientAssignedKeysConvention());

        builder.Properties<DateTimeOffset>().HaveColumnType("datetimeoffset(3)");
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
