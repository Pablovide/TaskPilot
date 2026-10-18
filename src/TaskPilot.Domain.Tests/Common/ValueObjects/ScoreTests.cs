using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class ScoreTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(13)]
    public void CreateAllowedValueSucceeds(int value)
    {
        var result = Score.Create(value);

        Assert.True(result.IsSuccess);
        Assert.Equal(value, result.Value.Value);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(14)]
    [InlineData(21)]
    [InlineData(int.MaxValue)]
    public void CreateDisallowedValueFails(int value)
    {
        var result = Score.Create(value);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.ScoreInvalid, result.Error);
    }

    [Fact]
    public void AllowedValuesAreTheFibonacciScale()
    {
        Assert.Equal([1, 2, 3, 5, 8, 13], Score.AllowedValues);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        Assert.Equal(Score.Create(5).Value, Score.Create(5).Value);
        Assert.NotEqual(Score.Create(5).Value, Score.Create(8).Value);
    }

    [Fact]
    public void ToStringReturnsNumber()
    {
        Assert.Equal("13", Score.Create(13).Value.ToString());
    }
}
