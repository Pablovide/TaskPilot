using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

/// <summary>
/// Writes every <see cref="DateTimeOffset"/> in UTC: Npgsql refuses any other offset for timestamp with time zone (ADR 0155).
/// The instant is unchanged; values read back have offset 0.
/// </summary>
public sealed class UtcDateTimeOffsetConverter : ValueConverter<DateTimeOffset, DateTimeOffset>
{
    public UtcDateTimeOffsetConverter()
        : base(value => value.ToUniversalTime(), value => value)
    {
    }
}
