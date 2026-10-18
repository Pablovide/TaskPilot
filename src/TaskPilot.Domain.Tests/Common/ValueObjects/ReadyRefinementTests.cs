using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class ReadyRefinementTests
{
    private static readonly Score Five = Score.Create(5).Value;

    [Fact]
    public void CreateWithValidPartsExposesThem()
    {
        var roundId = RefinementRoundId.New();
        var taskId = TaskItemId.New();

        var result = ReadyRefinement.Create(roundId, taskId, Five);

        Assert.True(result.IsSuccess);
        Assert.Equal(roundId, result.Value.RoundId);
        Assert.Equal(taskId, result.Value.TaskItemId);
        Assert.Equal(Five, result.Value.ConfirmedScore);
    }

    [Fact]
    public void CreateWithEmptyRoundIdFails()
    {
        var result = ReadyRefinement.Create(default, TaskItemId.New(), Five);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.ReadyRefinementInvalid, result.Error);
    }

    [Fact]
    public void CreateWithEmptyTaskIdFails()
    {
        var result = ReadyRefinement.Create(RefinementRoundId.New(), default, Five);

        Assert.Equal(CommonErrors.ReadyRefinementInvalid, result.Error);
    }

    [Fact]
    public void CreateWithDefaultScoreFails()
    {
        var result = ReadyRefinement.Create(RefinementRoundId.New(), TaskItemId.New(), default);

        Assert.Equal(CommonErrors.ReadyRefinementInvalid, result.Error);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        var roundId = RefinementRoundId.New();
        var taskId = TaskItemId.New();

        Assert.Equal(
            ReadyRefinement.Create(roundId, taskId, Five).Value,
            ReadyRefinement.Create(roundId, taskId, Five).Value);
    }
}
