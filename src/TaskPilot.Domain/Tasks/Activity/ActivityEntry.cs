using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>Append-only audit record of something that happened to a task. Created, never changed.</summary>
public sealed class ActivityEntry : AggregateRoot<ActivityEntryId>
{
    private ActivityEntry()
    {
        Actor = null!;
        Data = null!;
    }

    private ActivityEntry(
        ActivityEntryId id,
        TaskItemId taskItemId,
        Actor actor,
        ActivityType type,
        string data,
        TokenUsage? tokenUsage,
        DateTimeOffset occurredAt)
        : base(id)
    {
        TaskItemId = taskItemId;
        Actor = actor;
        Type = type;
        Data = data;
        TokenUsage = tokenUsage;
        OccurredAt = occurredAt;
    }

    public TaskItemId TaskItemId { get; private set; }

    public Actor Actor { get; private set; }

    public ActivityType Type { get; private set; }

    public string Data { get; private set; }

    public TokenUsage? TokenUsage { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static Result<ActivityEntry> Create(
        TaskItemId taskItemId,
        Actor actor,
        ActivityType type,
        string? data,
        TokenUsage? tokenUsage,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown activity type.");
        }

        if (string.IsNullOrWhiteSpace(data))
        {
            return Result.Failure<ActivityEntry>(TaskErrors.ActivityDataRequired);
        }

        return Result.Success(new ActivityEntry(ActivityEntryId.New(), taskItemId, actor, type, data, tokenUsage, now));
    }
}
