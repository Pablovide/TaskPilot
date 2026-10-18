using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class TokenUsageTests
{
    [Fact]
    public void ZeroHasNoTokens()
    {
        Assert.Equal(0, TokenUsage.Zero.Input);
        Assert.Equal(0, TokenUsage.Zero.Output);
        Assert.Equal(0, TokenUsage.Zero.Total);
    }

    [Fact]
    public void CreateValidValuesComputesTotal()
    {
        var result = TokenUsage.Create(100, 40);

        Assert.True(result.IsSuccess);
        Assert.Equal(100, result.Value.Input);
        Assert.Equal(40, result.Value.Output);
        Assert.Equal(140, result.Value.Total);
    }

    [Fact]
    public void CreateZeroValuesSucceeds()
    {
        Assert.True(TokenUsage.Create(0, 0).IsSuccess);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(-5, -5)]
    [InlineData(long.MinValue, 1)]
    public void CreateNegativeValueFails(long input, long output)
    {
        var result = TokenUsage.Create(input, output);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.TokenUsageNegative, result.Error);
    }

    [Fact]
    public void CreateTotalOverflowingFails()
    {
        var result = TokenUsage.Create(long.MaxValue, 1);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.TokenUsageOverflow, result.Error);
    }

    [Fact]
    public void AddSumsInputAndOutput()
    {
        var a = TokenUsage.Create(10, 5).Value;
        var b = TokenUsage.Create(1, 2).Value;

        var sum = a.Add(b);

        Assert.Equal(11, sum.Input);
        Assert.Equal(7, sum.Output);
        Assert.Equal(18, sum.Total);
    }

    [Fact]
    public void AddDoesNotMutateOperands()
    {
        var a = TokenUsage.Create(10, 5).Value;

        _ = a.Add(TokenUsage.Create(1, 1).Value);

        Assert.Equal(15, a.Total);
    }

    [Fact]
    public void AddZeroIsIdentity()
    {
        var a = TokenUsage.Create(10, 5).Value;

        Assert.Equal(a, a.Add(TokenUsage.Zero));
    }

    [Fact]
    public void AddOverflowThrows()
    {
        var big = TokenUsage.Create(long.MaxValue, 0).Value;

        Assert.Throws<OverflowException>(() => big.Add(TokenUsage.Create(1, 0).Value));
    }

    [Fact]
    public void AddNullThrows()
    {
        Assert.Throws<ArgumentNullException>(() => TokenUsage.Zero.Add(null!));
    }

    [Fact]
    public void EqualityIsByValue()
    {
        Assert.Equal(TokenUsage.Create(1, 2).Value, TokenUsage.Create(1, 2).Value);
        Assert.NotEqual(TokenUsage.Create(1, 2).Value, TokenUsage.Create(2, 1).Value);
    }
}
