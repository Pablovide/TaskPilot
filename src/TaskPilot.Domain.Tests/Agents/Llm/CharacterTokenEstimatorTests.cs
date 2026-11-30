using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Tests.Agents.Llm;

public sealed class CharacterTokenEstimatorTests
{
    private readonly CharacterTokenEstimator _estimator = new();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(8, 2)]
    [InlineData(4001, 1001)]
    public void EstimateIsCharactersOverFourRoundedUp(int characters, int tokens) =>
        Assert.Equal(tokens, _estimator.Estimate(new string('x', characters)));

    [Fact]
    public void EstimateRejectsNull() => Assert.Throws<ArgumentNullException>(() => _estimator.Estimate(null!));
}
