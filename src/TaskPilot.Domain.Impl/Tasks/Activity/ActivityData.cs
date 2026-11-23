using System.Buffers;
using System.Text;
using System.Text.Json;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// Serializer of the <c>ActivityEntry.Data</c> JSON, schema v1 (<c>docs/domain/activity.md</c>, ADR 0088/0089). One compact object,
/// camelCase names, <c>v</c> first, optional fields omitted when absent, ids as lowercase "D" Guids, enums by name. It only has
/// methods for what the schema allows, so a comment body, a description or a block reason cannot be passed in by construction.
/// </summary>
internal static class ActivityData
{
    private const int SchemaVersion = 1;

    public static string Empty() => Build(static _ => { });

    public static string TaskCreated(string key) => Build(w => w.WriteString("key", key));

    public static string StatusChanged(TaskItems.TaskStatus from, TaskItems.TaskStatus to, int? score) => Build(w =>
    {
        w.WriteString("from", from.ToString());
        w.WriteString("to", to.ToString());
        if (score is { } value)
        {
            w.WriteNumber("score", value);
        }
    });

    public static string Assigned(ActivityActorRef assignee) => Build(w => WriteRef(w, "assignee", assignee));

    public static string Reassigned(ActivityActorRef from, ActivityActorRef to) => Build(w =>
    {
        WriteRef(w, "from", from);
        WriteRef(w, "to", to);
    });

    public static string CommentAdded(CommentId commentId, CommentId? replyTo) => Build(w =>
    {
        w.WriteString("commentId", Id(commentId.Value));
        if (replyTo is { } parent)
        {
            w.WriteString("replyTo", Id(parent.Value));
        }
    });

    public static string CommentEdited(CommentId commentId) => Build(w => w.WriteString("commentId", Id(commentId.Value)));

    public static string DetailsEdited(bool titleChanged, bool descriptionChanged) => Build(w =>
    {
        w.WriteStartArray("fields");
        if (titleChanged)
        {
            w.WriteStringValue("title");
        }

        if (descriptionChanged)
        {
            w.WriteStringValue("description");
        }

        w.WriteEndArray();
    });

    public static string AttachmentAdded(AttachmentId attachmentId, string fileName, long sizeBytes) => Build(w =>
    {
        w.WriteString("attachmentId", Id(attachmentId.Value));
        w.WriteString("fileName", fileName);
        w.WriteNumber("sizeBytes", sizeBytes);
    });

    public static string Link(TaskLinkId linkId, TaskItemId targetTaskId, string? targetKey, LinkType linkType) => Build(w =>
    {
        w.WriteString("linkId", Id(linkId.Value));
        w.WriteString("targetTaskId", Id(targetTaskId.Value));
        if (targetKey is not null)
        {
            w.WriteString("targetKey", targetKey);
        }

        w.WriteString("linkType", linkType.ToString());
    });

    private static void WriteRef(Utf8JsonWriter writer, string name, ActivityActorRef actor)
    {
        writer.WriteStartObject(name);
        writer.WriteString("kind", actor.Kind.ToString());
        if (actor.UserId is { } id)
        {
            writer.WriteString("id", Id(id));
        }

        if (actor.Name is not null)
        {
            writer.WriteString("name", actor.Name);
        }

        writer.WriteEndObject();
    }

    private static string Id(Guid value) => value.ToString("D");

    private static string Build(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", SchemaVersion);
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
