using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class TaskLink : Entity<TaskLinkId>
{
    private TaskLink()
    {
    }

    private TaskLink(TaskLinkId id, TaskItemId targetTaskId, LinkType linkType)
        : base(id)
    {
        TargetTaskId = targetTaskId;
        LinkType = linkType;
    }

    public TaskItemId TargetTaskId { get; private set; }

    public LinkType LinkType { get; private set; }

    internal static TaskLink Create(TaskItemId targetTaskId, LinkType linkType) =>
        new(TaskLinkId.New(), targetTaskId, linkType);
}
