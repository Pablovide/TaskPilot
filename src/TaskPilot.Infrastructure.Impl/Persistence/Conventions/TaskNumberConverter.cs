using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Persistence.Conventions;

/// <summary>Stores a <see cref="TaskNumber"/> as int; a converted column, unlike a complex type, can be indexed.</summary>
public sealed class TaskNumberConverter : ValueConverter<TaskNumber, int>
{
    public TaskNumberConverter()
        : base(number => number.Value, value => TaskNumber.Create(value).Value)
    {
    }
}
