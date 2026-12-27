using System.Text.Json;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Projects.Projects;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>One test group per activity handler (A4/A10): entry type, actor, time, token usage, exact JSON shape, no sensitive text.</summary>
public class ActivityHandlerTests
{
    private const string SecretBody = "SECRET-COMMENT-BODY-91f3";
    private const string SecretDescription = "SECRET-DESCRIPTION-77ac";
    private const string SecretTitle = "SECRET-TITLE-5d2e";
    private const string SecretReason = "SECRET-BLOCK-REASON-c0de";

    private static readonly DateTimeOffset At = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private readonly FakeActivityEntryRepository _activity = new();
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeUserRepository _users = new();
    private readonly Project _project = ProjectBuilder.NewProject("TP");
    private readonly User _ada;
    private readonly TaskItem _task;
    private readonly TaskItem _other;

    public ActivityHandlerTests()
    {
        _ada = IdentityTestData.UserCreatedBy(IdentityTestData.InitialAdmin());
        _users.Items.Add(_ada);
        _projects.Items.Add(_project);
        _task = TaskItem.Create(
            _project.Id, TaskNumber.Create(42).Value, SecretTitle, SecretDescription, TaskTestData.Human(), 1m, TaskTestData.Now).Value;
        _other = TaskItem.Create(
            _project.Id, TaskNumber.Create(43).Value, "Other", "Other description", TaskTestData.Human(), 2m, TaskTestData.Now).Value;
        _task.ClearDomainEvents();
        _tasks.Items.Add(_task);
        _tasks.Items.Add(_other);
    }

    private static JsonElement Parse(string json) => JsonElement.Parse(json);

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name)];

    private ActivityEntry Single(Actor actor, ActivityType type)
    {
        var entry = Assert.Single(_activity.Entries);
        Assert.Equal(_task.Id, entry.TaskItemId);
        Assert.Equal(type, entry.Type);
        Assert.Equal(actor, entry.Actor);
        Assert.Equal(At, entry.OccurredAt);
        Assert.Null(entry.TokenUsage);
        Assert.Equal(1, Parse(entry.Data).GetProperty("v").GetInt32());
        Assert.Equal("v", Names(Parse(entry.Data))[0]);
        AssertNoSecrets(entry.Data);

        return entry;
    }

    private static void AssertNoSecrets(string data)
    {
        foreach (var secret in new[] { SecretBody, SecretDescription, SecretTitle, SecretReason })
        {
            Assert.DoesNotContain(secret, data, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TaskCreatedWritesKey()
    {
        var actor = TaskTestData.Human();
        var handler = new TaskCreatedActivityHandler(_activity, _projects);

        var result = await handler.HandleAsync(new TaskCreated(_task.Id, _project.Id, _task.Number, actor, At));

        Assert.True(result.IsSuccess);
        var data = Parse(Single(actor, ActivityType.TaskCreated).Data);
        Assert.Equal(["v", "key"], Names(data));
        Assert.Equal("TP-42", data.GetProperty("key").GetString());
    }

    [Fact]
    public async Task TaskCreatedWithUnknownProjectFailsAndWritesNothing()
    {
        var handler = new TaskCreatedActivityHandler(_activity, _projects);

        var result = await handler.HandleAsync(new TaskCreated(_task.Id, ProjectId.New(), _task.Number, TaskTestData.Agent, At));

        Assert.True(result.IsFailure);
        Assert.Empty(_activity.Entries);
    }

    [Theory]
    [InlineData(TaskStatus.Doing, TaskStatus.Review)]
    [InlineData(TaskStatus.Review, TaskStatus.Done)]
    public async Task StatusChangedWritesFromAndToWithoutScore(TaskStatus from, TaskStatus to)
    {
        var actor = TaskTestData.Human();

        await new TaskStatusChangedActivityHandler(_activity).HandleAsync(new TaskStatusChanged(_task.Id, from, to, actor, At));

        var data = Parse(Single(actor, ActivityType.StatusChanged).Data);
        Assert.Equal(["v", "from", "to"], Names(data));
        Assert.Equal(from.ToString(), data.GetProperty("from").GetString());
        Assert.Equal(to.ToString(), data.GetProperty("to").GetString());
    }

    [Fact]
    public async Task StatusChangedWritesScoreWhenTheMoveSetIt()
    {
        var actor = TaskTestData.Agent;

        await new TaskStatusChangedActivityHandler(_activity).HandleAsync(
            new TaskStatusChanged(_task.Id, TaskStatus.Backlog, TaskStatus.ToDo, actor, At, Score.Create(5).Value));

        var data = Parse(Single(actor, ActivityType.StatusChanged).Data);
        Assert.Equal(["v", "from", "to", "score"], Names(data));
        Assert.Equal("Backlog", data.GetProperty("from").GetString());
        Assert.Equal("ToDo", data.GetProperty("to").GetString());
        Assert.Equal(5, data.GetProperty("score").GetInt32());
    }

    [Fact]
    public async Task AssignedWritesAssigneeRefWithNameSnapshotAndUsesByAsActor()
    {
        var by = TaskTestData.Human();

        await new TaskAssignedActivityHandler(_activity, _users).HandleAsync(
            new TaskAssigned(_task.Id, Actor.Human(_ada.Id), by, At));

        var data = Parse(Single(by, ActivityType.Assigned).Data);
        Assert.Equal(["v", "assignee"], Names(data));
        var assignee = data.GetProperty("assignee");
        Assert.Equal(["kind", "id", "name"], Names(assignee));
        Assert.Equal("Human", assignee.GetProperty("kind").GetString());
        Assert.Equal(_ada.Id.Value.ToString("D"), assignee.GetProperty("id").GetString());
        Assert.Equal("Ada Lovelace", assignee.GetProperty("name").GetString());
    }

    [Fact]
    public async Task AssignedToUnknownUserOmitsNameAndStillWrites()
    {
        var stranger = Actor.Human(UserId.New());

        await new TaskAssignedActivityHandler(_activity, _users).HandleAsync(new TaskAssigned(_task.Id, stranger, stranger, At));

        var assignee = Parse(Single(stranger, ActivityType.Assigned).Data).GetProperty("assignee");
        Assert.Equal(["kind", "id"], Names(assignee));
    }

    [Fact]
    public async Task AssignedToAgentHasKindOnly()
    {
        var by = TaskTestData.Human();

        await new TaskAssignedActivityHandler(_activity, _users).HandleAsync(new TaskAssigned(_task.Id, TaskTestData.Agent, by, At));

        var assignee = Parse(Single(by, ActivityType.Assigned).Data).GetProperty("assignee");
        Assert.Equal(["kind"], Names(assignee));
        Assert.Equal("Agent", assignee.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task ReassignedWritesBothRefsAndUsesByAsActor()
    {
        var by = Actor.Human(_ada.Id);

        await new TaskReassignedActivityHandler(_activity, _users).HandleAsync(
            new TaskReassigned(_task.Id, TaskTestData.Agent, by, by, At));

        // 3.7 (C14): human -> agent writes AgentHandover instead, so the agent -> human direction carries both refs here.
        var data = Parse(Single(by, ActivityType.Reassigned).Data);
        Assert.Equal(["v", "from", "to"], Names(data));
        Assert.Equal(["kind"], Names(data.GetProperty("from")));
        Assert.Equal("Agent", data.GetProperty("from").GetProperty("kind").GetString());
        Assert.Equal(["kind", "id", "name"], Names(data.GetProperty("to")));
        Assert.Equal("Ada Lovelace", data.GetProperty("to").GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(UnassignReason.MovedToBacklog)]
    [InlineData(UnassignReason.MovedToToDo)]
    public async Task UnassignedWritesTheFormerAssigneeAndTheReason(UnassignReason reason)
    {
        var by = TaskTestData.Human();

        await new TaskUnassignedActivityHandler(_activity, _users).HandleAsync(
            new TaskUnassigned(_task.Id, Actor.Human(_ada.Id), by, reason, At));

        var data = Parse(Single(by, ActivityType.Unassigned).Data);
        Assert.Equal(["v", "from", "reason"], Names(data));
        Assert.Equal(["kind", "id", "name"], Names(data.GetProperty("from")));
        Assert.Equal("Ada Lovelace", data.GetProperty("from").GetProperty("name").GetString());
        Assert.Equal(reason.ToString(), data.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task BlockedStoresNoReason()
    {
        var actor = TaskTestData.Human();

        await new TaskBlockedActivityHandler(_activity).HandleAsync(new TaskBlocked(_task.Id, SecretReason, actor, At));

        var entry = Single(actor, ActivityType.Blocked);
        Assert.Equal("{\"v\":1}", entry.Data);
    }

    [Fact]
    public async Task UnblockedWritesVersionOnly()
    {
        var actor = TaskTestData.Human();

        await new TaskUnblockedActivityHandler(_activity).HandleAsync(new TaskUnblocked(_task.Id, actor, At));

        Assert.Equal("{\"v\":1}", Single(actor, ActivityType.Unblocked).Data);
    }

    [Fact]
    public async Task CommentAddedLinksTheCommentWithoutReplyToAndNeverTheBody()
    {
        var author = TaskTestData.Human();
        var comment = _task.AddComment(author, SecretBody, null, TaskTestData.Now).Value;

        await new CommentAddedActivityHandler(_activity, _tasks).HandleAsync(new CommentAdded(_task.Id, comment.Id, author, At));

        var data = Parse(Single(author, ActivityType.CommentAdded).Data);
        Assert.Equal(["v", "commentId"], Names(data));
        Assert.Equal(comment.Id.Value.ToString("D"), data.GetProperty("commentId").GetString());
    }

    [Fact]
    public async Task CommentAddedWritesReplyToFromTheLoadedComment()
    {
        var author = TaskTestData.Human();
        var parent = _task.AddComment(author, SecretBody, null, TaskTestData.Now).Value;
        var reply = _task.AddComment(author, SecretBody, parent.Id, TaskTestData.Now).Value;

        await new CommentAddedActivityHandler(_activity, _tasks).HandleAsync(new CommentAdded(_task.Id, reply.Id, author, At));

        var data = Parse(Single(author, ActivityType.CommentAdded).Data);
        Assert.Equal(["v", "commentId", "replyTo"], Names(data));
        Assert.Equal(parent.Id.Value.ToString("D"), data.GetProperty("replyTo").GetString());
    }

    [Fact]
    public async Task CommentAddedForMissingTaskStillWritesWithoutReplyTo()
    {
        var author = TaskTestData.Human();
        _tasks.Items.Clear();

        var result = await new CommentAddedActivityHandler(_activity, _tasks).HandleAsync(
            new CommentAdded(_task.Id, CommentId.New(), author, At));

        Assert.True(result.IsSuccess);
        Assert.Equal(["v", "commentId"], Names(Parse(Single(author, ActivityType.CommentAdded).Data)));
    }

    [Fact]
    public async Task CommentEditedWritesCommentIdOnly()
    {
        var editor = TaskTestData.Human();
        var id = CommentId.New();

        await new CommentEditedActivityHandler(_activity).HandleAsync(new CommentEdited(_task.Id, id, editor, At));

        var data = Parse(Single(editor, ActivityType.CommentEdited).Data);
        Assert.Equal(["v", "commentId"], Names(data));
        Assert.Equal(id.Value.ToString("D"), data.GetProperty("commentId").GetString());
    }

    [Theory]
    [InlineData(true, false, "title")]
    [InlineData(false, true, "description")]
    [InlineData(true, true, "title,description")]
    public async Task DetailsEditedWritesFieldNamesOnly(bool title, bool description, string expected)
    {
        var actor = TaskTestData.Human();

        await new TaskDetailsEditedActivityHandler(_activity).HandleAsync(new TaskDetailsEdited(_task.Id, title, description, actor, At));

        var data = Parse(Single(actor, ActivityType.DetailsEdited).Data);
        Assert.Equal(["v", "fields"], Names(data));
        Assert.Equal(expected.Split(','), data.GetProperty("fields").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    [Fact]
    public async Task AttachmentAddedWritesIdNameAndSize()
    {
        var actor = TaskTestData.Human();
        var id = AttachmentId.New();

        await new AttachmentAddedActivityHandler(_activity).HandleAsync(new AttachmentAdded(_task.Id, id, "design.pdf", 245760, actor, At));

        var data = Parse(Single(actor, ActivityType.AttachmentAdded).Data);
        Assert.Equal(["v", "attachmentId", "fileName", "sizeBytes"], Names(data));
        Assert.Equal(id.Value.ToString("D"), data.GetProperty("attachmentId").GetString());
        Assert.Equal("design.pdf", data.GetProperty("fileName").GetString());
        Assert.Equal(245760, data.GetProperty("sizeBytes").GetInt64());
    }

    [Fact]
    public async Task AttachmentAddedKeepsNonAsciiFileNameIntact()
    {
        var actor = TaskTestData.Human();

        await new AttachmentAddedActivityHandler(_activity).HandleAsync(
            new AttachmentAdded(_task.Id, AttachmentId.New(), "diseño \"final\" <v2>.pdf", 1, actor, At));

        var data = Parse(Single(actor, ActivityType.AttachmentAdded).Data);
        Assert.Equal("diseño \"final\" <v2>.pdf", data.GetProperty("fileName").GetString());
    }

    [Fact]
    public async Task ActivityAttachmentRemovedHasFileName()
    {
        var actor = TaskTestData.Human();
        var id = AttachmentId.New();
        await new AttachmentRemovedActivityHandler(_activity).HandleAsync(new AttachmentRemoved(_task.Id, id, "design.pdf", actor, At));
        var data = Parse(Single(actor, ActivityType.AttachmentRemoved).Data);
        Assert.Equal(["v", "attachmentId", "fileName"], Names(data));
        Assert.Equal(id.Value.ToString("D"), data.GetProperty("attachmentId").GetString());
        Assert.Equal("design.pdf", data.GetProperty("fileName").GetString());
    }

    [Theory]
    [InlineData(LinkType.RelatesTo)]
    [InlineData(LinkType.Blocks)]
    [InlineData(LinkType.DependsOn)]
    public async Task LinkAddedWritesTargetKeyFromSourceProjectAndTargetNumber(LinkType type)
    {
        var actor = TaskTestData.Human();
        var linkId = TaskLinkId.New();

        await new TaskLinkAddedActivityHandler(_activity, _tasks, _projects).HandleAsync(
            new TaskLinkAdded(_task.Id, linkId, _other.Id, type, actor, At));

        var data = Parse(Single(actor, ActivityType.LinkAdded).Data);
        Assert.Equal(["v", "linkId", "targetTaskId", "targetKey", "linkType"], Names(data));
        Assert.Equal(linkId.Value.ToString("D"), data.GetProperty("linkId").GetString());
        Assert.Equal(_other.Id.Value.ToString("D"), data.GetProperty("targetTaskId").GetString());
        Assert.Equal("TP-43", data.GetProperty("targetKey").GetString());
        Assert.Equal(type.ToString(), data.GetProperty("linkType").GetString());
    }

    [Fact]
    public async Task LinkAddedWithUnresolvableTargetOmitsKeyAndStillWrites()
    {
        var actor = TaskTestData.Human();

        var result = await new TaskLinkAddedActivityHandler(_activity, _tasks, _projects).HandleAsync(
            new TaskLinkAdded(_task.Id, TaskLinkId.New(), TaskItemId.New(), LinkType.Blocks, actor, At));

        Assert.True(result.IsSuccess);
        Assert.Equal(["v", "linkId", "targetTaskId", "linkType"], Names(Parse(Single(actor, ActivityType.LinkAdded).Data)));
    }

    [Fact]
    public async Task LinkRemovedWritesTheSameShapeAsLinkAdded()
    {
        var actor = TaskTestData.Human();
        var linkId = TaskLinkId.New();

        await new TaskLinkRemovedActivityHandler(_activity, _tasks, _projects).HandleAsync(
            new TaskLinkRemoved(_task.Id, linkId, _other.Id, LinkType.DependsOn, actor, At));

        var data = Parse(Single(actor, ActivityType.LinkRemoved).Data);
        Assert.Equal(["v", "linkId", "targetTaskId", "targetKey", "linkType"], Names(data));
        Assert.Equal("TP-43", data.GetProperty("targetKey").GetString());
        Assert.Equal("DependsOn", data.GetProperty("linkType").GetString());
    }

    [Fact]
    public async Task LinkRemovedWithUnresolvableTargetOmitsKey()
    {
        var actor = TaskTestData.Human();

        var result = await new TaskLinkRemovedActivityHandler(_activity, _tasks, _projects).HandleAsync(
            new TaskLinkRemoved(_task.Id, TaskLinkId.New(), TaskItemId.New(), LinkType.RelatesTo, actor, At));

        Assert.True(result.IsSuccess);
        Assert.Equal(["v", "linkId", "targetTaskId", "linkType"], Names(Parse(Single(actor, ActivityType.LinkRemoved).Data)));
    }

    [Fact]
    public async Task HandlersWriteOnlyTheEntryAndRaiseNoEvents()
    {
        var actor = TaskTestData.Human();

        await new TaskLinkAddedActivityHandler(_activity, _tasks, _projects).HandleAsync(
            new TaskLinkAdded(_task.Id, TaskLinkId.New(), _other.Id, LinkType.Blocks, actor, At));

        Assert.Empty(_tasks.Added);
        Assert.Empty(_tasks.Updated);
        Assert.Empty(_projects.Updated);
        Assert.Empty(_task.DomainEvents);
        Assert.Empty(Assert.Single(_activity.Entries).DomainEvents);
    }
}
