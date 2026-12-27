using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

/// <summary>Stores a <see cref="Score"/> as smallint; EF cannot map a nullable struct as a complex type.</summary>
public sealed class ScoreConverter : ValueConverter<Score, byte>
{
    public ScoreConverter()
        : base(score => (byte)score.Value, value => Score.Create(value).Value)
    {
    }
}
