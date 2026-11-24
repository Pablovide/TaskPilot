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
        string? model,
        decimal? estimatedCostUsd,
        DateTimeOffset occurredAt)
        : base(id)
    {
        TaskItemId = taskItemId;
        Actor = actor;
        Type = type;
        Data = data;
        TokenUsage = tokenUsage;
        Model = model;
        EstimatedCostUsd = estimatedCostUsd;
        OccurredAt = occurredAt;
    }

    /// <summary>Longest accepted model name (matches the column).</summary>
    public const int ModelMaxLength = 200;

    /// <summary>Largest accepted estimated cost: the range of decimal(18,6).</summary>
    public const decimal EstimatedCostMax = 999_999_999_999.999999m;

    public TaskItemId TaskItemId { get; private set; }

    public Actor Actor { get; private set; }

    public ActivityType Type { get; private set; }

    public string Data { get; private set; }

    public TokenUsage? TokenUsage { get; private set; }

    /// <summary>The model that produced the entry (agent entries only); null for human and system entries.</summary>
    public string? Model { get; private set; }

    /// <summary>Estimated cost in US dollars (R12); null when unknown. Local inference stores 0.</summary>
    public decimal? EstimatedCostUsd { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static Result<ActivityEntry> Create(
        TaskItemId taskItemId,
        Actor actor,
        ActivityType type,
        string? data,
        TokenUsage? tokenUsage,
        DateTimeOffset now) =>
        Create(taskItemId, actor, type, data, tokenUsage, null, null, now);

    /// <summary>Creates an entry that also records the model and the estimated cost (R12, ADR 0096).</summary>
    public static Result<ActivityEntry> Create(
        TaskItemId taskItemId,
        Actor actor,
        ActivityType type,
        string? data,
        TokenUsage? tokenUsage,
        string? model,
        decimal? estimatedCostUsd,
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

        if (model is not null && (string.IsNullOrWhiteSpace(model) || model.Length > ModelMaxLength))
        {
            return Result.Failure<ActivityEntry>(TaskErrors.ActivityModelInvalid);
        }

        if (estimatedCostUsd is < 0 or > EstimatedCostMax)
        {
            return Result.Failure<ActivityEntry>(TaskErrors.ActivityCostInvalid);
        }

        return Result.Success(new ActivityEntry(
            ActivityEntryId.New(), taskItemId, actor, type, data, tokenUsage, model, estimatedCostUsd, now));
    }
}
