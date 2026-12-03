using TaskPilot.Domain.Agents.Refinement;
using static TaskPilot.Domain.Tests.Agents.Refinement.RefinementTestData;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

/// <summary>3.6 review 1 R1-15: a failed promotion rides on the round's pending RefinementRoundEvaluated (one timeline entry).</summary>
public sealed class RefinementPromotionFailureTests
{
    [Fact]
    public void ThePendingEvaluationCarriesTheErrorCode()
    {
        var round = ReadyRound();

        round.RecordPromotionFailure("Tasks.Blocked");

        var evaluated = Assert.Single(round.DomainEvents.OfType<RefinementRoundEvaluated>());
        Assert.Equal("Tasks.Blocked", evaluated.PromotionError);
        Assert.Equal(RefinementOutcome.Ready, evaluated.Outcome);
    }

    [Fact]
    public void AnEvaluationWithoutAFailureHasNoError()
    {
        Assert.Null(Assert.Single(ReadyRound().DomainEvents.OfType<RefinementRoundEvaluated>()).PromotionError);
    }

    [Fact]
    public void ARoundThatIsNotReadyOrAlreadySavedIsAProgrammingError()
    {
        var open = Round();
        Assert.Throws<InvalidOperationException>(() => open.RecordPromotionFailure("Tasks.Blocked"));

        var saved = ReadyRound();
        saved.ClearDomainEvents();
        Assert.Throws<InvalidOperationException>(() => saved.RecordPromotionFailure("Tasks.Blocked"));
    }
}
