using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class TaskNumberTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(int.MaxValue)]
    public void CreatePositiveValueSucceeds(int value)
    {
        var result = TaskNumber.Create(value);

        Assert.True(result.IsSuccess);
        Assert.Equal(value, result.Value.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void CreateNonPositiveValueFails(int value)
    {
        var result = TaskNumber.Create(value);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.TaskNumberInvalid, result.Error);
    }

    [Fact]
    public void EqualityIsByValueAndToStringIsNumber()
    {
        Assert.Equal(TaskNumber.Create(7).Value, TaskNumber.Create(7).Value);
        Assert.NotEqual(TaskNumber.Create(7).Value, TaskNumber.Create(8).Value);
        Assert.Equal("7", TaskNumber.Create(7).Value.ToString());
    }
}
