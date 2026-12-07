using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

internal static class TaskTestData
{
    public static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset Later = Now.AddHours(1);

    public static readonly Actor Agent = Actor.Agent();

    /// <summary>R1-02: reverses the task's reassignments in place, as a fresh EF load without an ordered include may return them.</summary>
    public static void ShuffleReassignments(TaskItem task) =>
        ((List<Reassignment>)typeof(TaskItem).GetField("_reassignments", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(task)!).Reverse();

    public static Actor Human() => Actor.Human(UserId.New());

    public static BranchName Branch(string name = "feature/tp-1") => BranchName.Create(name).Value;

    public static void AssertSuccess(Result result) => Assert.True(result.IsSuccess, result.Error.Code);

    public static TaskItem NewTask(Actor? reporter = null, string title = "Fix login")
    {
        var result = TaskItem.Create(
            ProjectId.New(), TaskNumber.Create(1).Value, title, "Details", reporter ?? Human(), 1m, Now);
        AssertSuccess(result);
        var task = result.Value;
        task.ClearDomainEvents();

        return task;
    }

    // A ReadyRefinement can only come from a real Ready round, so run a question-free round to Ready.
    public static ReadyRefinement Ready(TaskItemId taskId, int score = 5)
    {
        var round = RefinementRound.Create(taskId, 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, Score.Create(score).Value, [], "Rationale.", AgentRunId.New(), Now).Value;
        AssertSuccess(round.Evaluate(RefinementOutcome.Ready, round.ProposedScore, "Rationale.", AgentRunId.New(), Now));

        return round.ToReadyRefinement().Value;
    }

    public static TaskItem TaskIn(TaskStatus status, Actor? assignee = null)
    {
        var task = NewTask();
        var actor = Human();
        if (status == TaskStatus.Backlog)
        {
            return task;
        }

        AssertSuccess(task.PromoteToToDo(Ready(task.Id), actor, Now));
        if (status >= TaskStatus.Doing)
        {
            AssertSuccess(task.Assign(assignee ?? actor, assignee ?? actor, Now));
            AssertSuccess(task.StartDoing(actor, Now));
        }

        if (status >= TaskStatus.Review)
        {
            AssertSuccess(task.SendToReview(actor, Now));
        }

        if (status == TaskStatus.Done)
        {
            AssertSuccess(task.Complete(actor, Now));
        }

        task.ClearDomainEvents();

        return task;
    }

    public static TaskItem AssignedToHuman(out Actor assignee)
    {
        var task = NewTask();
        assignee = Human();
        AssertSuccess(task.Assign(assignee, assignee, Now));
        task.ClearDomainEvents();

        return task;
    }
}
