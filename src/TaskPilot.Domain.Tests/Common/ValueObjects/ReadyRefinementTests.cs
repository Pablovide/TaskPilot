using System.Reflection;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Refinement.RefinementTestData;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class ReadyRefinementTests
{
    [Fact]
    public void ReadyRoundProducesProofCarryingItsParts()
    {
        var round = ReadyRound(8);

        var result = round.ToReadyRefinement();

        Assert.True(result.IsSuccess);
        Assert.Equal(round.Id, result.Value.RoundId);
        Assert.Equal(round.TaskItemId, result.Value.TaskItemId);
        Assert.Equal(8, result.Value.ConfirmedScore.Value);
    }

    [Fact]
    public void RoundThatIsNotReadyProducesNoProof()
    {
        var result = Round().ToReadyRefinement();

        Assert.True(result.IsFailure);
        Assert.Equal(RefinementErrors.NotReady, result.Error);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        var round = ReadyRound();

        Assert.Equal(round.ToReadyRefinement().Value, round.ToReadyRefinement().Value);
    }

    [Fact]
    public void ProofsOfDifferentRoundsDiffer()
    {
        Assert.NotEqual(ReadyRound().ToReadyRefinement().Value, ReadyRound().ToReadyRefinement().Value);
    }

    [Fact]
    public void FactoryIsNotPublic()
    {
        var create = typeof(ReadyRefinement).GetMethod("Create", BindingFlags.Static | BindingFlags.Public);

        Assert.Null(create);
    }
}
