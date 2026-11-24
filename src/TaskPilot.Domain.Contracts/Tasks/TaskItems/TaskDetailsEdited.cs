using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

// Names of the changed fields only, never their contents.
public sealed record TaskDetailsEdited(
    TaskItemId TaskItemId,
    bool TitleChanged,
    bool DescriptionChanged,
    Actor By,
    DateTimeOffset OccurredAt) : IDomainEvent;
