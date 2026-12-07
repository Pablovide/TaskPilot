using System.Net;
using System.Text.Json;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Api.Tests.Http;

/// <summary>AssignTask (P3, C12, C20): 202 with the run and its Location when a pipeline run was queued, 200 with the task and its ETag otherwise, and the hand-over 409 codes.</summary>
public sealed class AssignTaskHttpTests : IAsyncLifetime
{
    private const string ToAgent = """{"assignee":{"kind":"Agent"},"contextNote":"Over to the agent","workingBranch":"alp-1-fix","instruction":"Fix the greeting."}""";

    private AssignTaskHarness _h = null!;

    public async Task InitializeAsync() => _h = await AssignTaskHarness.StartAsync();

    public async Task DisposeAsync() => await _h.DisposeAsync();

    private Actor Me => Actor.Human(_h.Store.User);

    private async Task<HttpResponseMessage> Send(string json) => await _h.Client.SendAsync(_h.Assign(json));

    private async Task<HttpResponseMessage> Move(string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{_h.Store.Task.Id.Value}/moves")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AgentApiHarness.Token(_h.Store.User.Value));
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return await _h.Client.SendAsync(request);
    }

    private static async Task<JsonDocument> Body(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static string ToHuman(Guid id) =>
        $$"""{"assignee":{"kind":"Human","userId":"{{id}}"},"contextNote":"Back to you","workingBranch":"alp-1-fix"}""";

    [Fact]
    public async Task AssignTaskHandOverToAgentReturns202WithRunAndLocation()
    {
        Assert.True(_h.Store.Task.Assign(Me, Me, DateTimeOffset.UtcNow).IsSuccess);

        using var response = await Send(ToAgent);
        using var body = await Body(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var run = Assert.Single(_h.Store.Runs);
        Assert.EndsWith($"/api/v1/agent-runs/{run.Id.Value}", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal("2", response.Headers.GetValues("Retry-After").Single());
        Assert.Equal(run.Id.Value.ToString(), body.RootElement.GetProperty("id").GetString());
        Assert.Equal("Pipeline", body.RootElement.GetProperty("kind").GetString());
        Assert.Equal("Fix the greeting.", _h.Agent.Received!.Instruction);
        Assert.Equal("Over to the agent", _h.Agent.Received.ContextNote);
    }

    [Fact]
    public async Task AssignTaskFirstAssignmentToAgentReturns202()
    {
        using var response = await Send("""{"assignee":{"kind":"Agent"},"instruction":"Fix the greeting."}""");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.True(_h.Agent.Received!.Assignee.IsAgent);
        Assert.Null(_h.Agent.Received.ContextNote);
    }

    [Fact]
    public async Task AssignTaskWithoutContextNoteSucceeds()
    {
        Assert.True(_h.Store.Task.Assign(Me, Me, DateTimeOffset.UtcNow).IsSuccess);
        var humanId = Guid.NewGuid();
        using (var reassign = await Send("{\"assignee\":{\"kind\":\"Human\",\"userId\":\"" + humanId.ToString("D") + "\"},\"workingBranch\":\"alp-1-fix\"}"))
        {
            Assert.Equal(HttpStatusCode.OK, reassign.StatusCode);
        }
        using var response = await Send("""{"assignee":{"kind":"Agent"},"instruction":"Fix the greeting."}""");
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Null(_h.Agent.Received!.ContextNote);
    }

    [Fact]
    public async Task MoveTaskActiveRunReturns409AgentRunActive()
    {
        _h.Store.AddRun();
        using var response = await Move("""{"to":"ToDo","score":3}""");
        using var body = await Body(response);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Tasks.AgentRunActive", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task MoveTaskDoneToToDoReturns200()
    {
        var task = _h.Store.Task;
        Assert.True(task.PromoteManually(Score.Create(5).Value, Me, DateTimeOffset.UtcNow).IsSuccess);
        Assert.True(task.Assign(Me, Me, DateTimeOffset.UtcNow).IsSuccess);
        Assert.True(task.StartDoing(Me, DateTimeOffset.UtcNow).IsSuccess);
        Assert.True(task.SendToReview(Me, DateTimeOffset.UtcNow).IsSuccess);
        Assert.True(task.Complete(Me, DateTimeOffset.UtcNow).IsSuccess);
        using var response = await Move("""{"to":"ToDo"}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TaskStatus.ToDo, task.Status);
    }

    [Fact]
    public async Task AssignTaskHumanToHumanReturns200()
    {
        Assert.True(_h.Store.Task.Assign(Me, Me, DateTimeOffset.UtcNow).IsSuccess);

        using var response = await Send(ToHuman(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers.ETag);
        Assert.Null(response.Headers.Location);
        Assert.Null(_h.Agent.Received);
        Assert.Empty(_h.Store.Runs);
    }

    [Fact]
    public async Task AssignTaskAgentRunActiveMaps409()
    {
        Assert.True(_h.Store.Task.Assign(Actor.Agent(), Me, DateTimeOffset.UtcNow).IsSuccess);
        _h.Agent.Error = TaskErrors.AgentRunActive;

        using var response = await Send(ToHuman(_h.Store.User.Value));
        using var body = await Body(response);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Tasks.AgentRunActive", body.RootElement.GetProperty("code").GetString());
        Assert.False(_h.Agent.Received!.Assignee.IsAgent);
    }

    [Fact]
    public async Task AssignTaskAgentHandoverNotAllowedMaps409()
    {
        _h.Agent.Error = TaskErrors.AgentHandoverNotAllowed;

        using var response = await Send(ToAgent);
        using var body = await Body(response);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Tasks.AgentHandoverNotAllowed", body.RootElement.GetProperty("code").GetString());
        Assert.Empty(_h.Store.Runs);
    }

    [Fact]
    public async Task AssignTaskInstructionRequiredMaps400OnTheInstructionField()
    {
        _h.Agent.Error = TaskErrors.InstructionRequired;

        using var response = await Send("""{"assignee":{"kind":"Agent"}}""");
        using var body = await Body(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("instruction", out _));
    }

    [Fact]
    public async Task AssignTaskRunAlreadyActiveMaps409()
    {
        _h.Agent.Error = AgentErrors.RunAlreadyActive;

        using var response = await Send(ToAgent);
        using var body = await Body(response);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Agents.RunAlreadyActive", body.RootElement.GetProperty("code").GetString());
    }
}
