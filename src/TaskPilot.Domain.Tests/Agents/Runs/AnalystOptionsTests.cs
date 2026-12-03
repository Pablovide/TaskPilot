using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 C9: analyst settings (R7, R8) with defaults and validation.</summary>
public sealed class AnalystOptionsTests
{
    [Fact]
    public void DefaultsAreTheContractValuesAndValid()
    {
        var options = AnalystOptions.Default;

        Assert.Equal(0.2f, options.Temperature);
        Assert.Equal(1024, options.MaxOutputTokens);
        Assert.Equal(5, options.MaxQuestionsPerRound);
        Assert.Equal(RefinementRound.DefaultMaxRounds, options.MaxRounds);
        Assert.Equal(3, options.MaxRounds);
        Assert.Equal(0.4, options.RepositoryContextShare);
        Assert.Empty(options.Validate());
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(2f, true)]
    [InlineData(-0.1f, false)]
    [InlineData(2.1f, false)]
    [InlineData(float.NaN, false)]
    public void TemperatureIsBetweenZeroAndTwo(float temperature, bool valid)
    {
        Assert.Equal(valid, new AnalystOptions { Temperature = temperature }.Validate().Count == 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void TokensAndQuestionsMustBePositive(int value)
    {
        Assert.Single(new AnalystOptions { MaxOutputTokens = value }.Validate());
        Assert.Single(new AnalystOptions { MaxQuestionsPerRound = value }.Validate());
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(10, true)]
    [InlineData(0, false)]
    [InlineData(11, false)]
    public void MaxRoundsIsBetweenOneAndTen(int rounds, bool valid)
    {
        Assert.Equal(valid, new AnalystOptions { MaxRounds = rounds }.Validate().Count == 0);
    }

    [Theory]
    [InlineData(0.01, true)]
    [InlineData(0.99, true)]
    [InlineData(0.0, false)]
    [InlineData(1.0, false)]
    [InlineData(-0.2, false)]
    [InlineData(double.NaN, false)]
    public void RepositoryContextShareIsStrictlyBetweenZeroAndOne(double share, bool valid)
    {
        Assert.Equal(valid, new AnalystOptions { RepositoryContextShare = share }.Validate().Count == 0);
    }
}
