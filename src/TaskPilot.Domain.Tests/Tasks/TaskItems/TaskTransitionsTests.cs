using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskTransitionsTests
{
    private static readonly Dictionary<(TaskStatus, TaskStatus), BoardDragCommand> Allowed = new()
    {
        [(TaskStatus.Backlog, TaskStatus.ToDo)] = BoardDragCommand.PromoteManually,
        [(TaskStatus.ToDo, TaskStatus.Doing)] = BoardDragCommand.StartDoing,
        [(TaskStatus.Doing, TaskStatus.Review)] = BoardDragCommand.SendToReview,
        [(TaskStatus.Review, TaskStatus.Doing)] = BoardDragCommand.ReturnToDoing,
        [(TaskStatus.Review, TaskStatus.Done)] = BoardDragCommand.Complete,
        [(TaskStatus.ToDo, TaskStatus.Backlog)] = BoardDragCommand.ReturnToBacklog,
        [(TaskStatus.Doing, TaskStatus.Backlog)] = BoardDragCommand.ReturnToBacklog,
        [(TaskStatus.Review, TaskStatus.Backlog)] = BoardDragCommand.ReturnToBacklog,
        [(TaskStatus.Done, TaskStatus.Backlog)] = BoardDragCommand.ReturnToBacklog,
        [(TaskStatus.Doing, TaskStatus.ToDo)] = BoardDragCommand.ReturnToToDo,
        [(TaskStatus.Review, TaskStatus.ToDo)] = BoardDragCommand.ReturnToToDo,
        [(TaskStatus.Done, TaskStatus.ToDo)] = BoardDragCommand.ReturnToToDo,
    };

    public static TheoryData<TaskStatus, TaskStatus> AllPairs()
    {
        var data = new TheoryData<TaskStatus, TaskStatus>();
        foreach (var from in Enum.GetValues<TaskStatus>())
        {
            foreach (var to in Enum.GetValues<TaskStatus>())
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void ForDragCoversEveryPairOfTheC2Table(TaskStatus from, TaskStatus to)
    {
        var result = TaskTransitions.ForDrag(from, to);

        if (Allowed.TryGetValue((from, to), out var expected))
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(expected, result.Value);
        }
        else
        {
            Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        }
    }

    [Fact]
    public void DragFromBacklogToToDoIsAManualPromotion()
    {
        var result = TaskTransitions.ForDrag(TaskStatus.Backlog, TaskStatus.ToDo);

        Assert.True(result.IsSuccess);
        Assert.Equal(BoardDragCommand.PromoteManually, result.Value);
    }

    [Fact]
    public void BacklogCanOnlyGoToToDoByDrag()
    {
        foreach (var to in new[] { TaskStatus.Backlog, TaskStatus.Doing, TaskStatus.Review, TaskStatus.Done })
        {
            Assert.Equal(TaskErrors.InvalidTransition, TaskTransitions.ForDrag(TaskStatus.Backlog, to).Error);
        }
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public void SameColumnIsNotATransition(TaskStatus status)
    {
        Assert.Equal(TaskErrors.InvalidTransition, TaskTransitions.ForDrag(status, status).Error);
    }

    [Fact]
    public void UnknownStatusIsAProgrammingError()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskTransitions.ForDrag((TaskStatus)99, TaskStatus.Done));
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskTransitions.ForDrag(TaskStatus.Done, (TaskStatus)99));
    }
}
