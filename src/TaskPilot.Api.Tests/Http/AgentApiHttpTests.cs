using System.Net;
using System.Text.Json;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Api.Tests.Http;

public sealed class AgentApiHttpTests : IAsyncLifetime
{
    private AgentApiHarness _h = null!;
    public async Task InitializeAsync() => _h = await AgentApiHarness.StartAsync();
    public async Task DisposeAsync() => await _h.DisposeAsync();
    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? json = null) => await _h.Client.SendAsync(_h.Request(method, path, json));
    private static async Task<JsonDocument> Body(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    private string TaskPath => $"tasks/{_h.Store.Task.Id.Value}";
    private static string RunPath(Guid id) => $"agent-runs/{id}";

    [Fact]
    public async Task QueueAnalystRunReturns202WithLocationAndRetryAfter()
    {
        using var r = await Send(HttpMethod.Post, $"{TaskPath}/analyst-runs");
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode); Assert.EndsWith("/api/v1/agent-runs/" + _h.Store.Runs.Single().Id.Value, r.Headers.Location!.ToString()); Assert.Contains("Retry-After", r.Headers.ToString());
    }
    private AgentRun AddRetryableRun()
    {
        var now = DateTimeOffset.UtcNow.AddMinutes(-1);
        var project = _h.Store.Project;
        Assert.True(project.LinkRepository(RepositoryUrl.Create("https://github.com/octocat/Hello-World.git").Value, BranchName.Create("main").Value, null, Role.Admin, []).IsSuccess);
        var link = project.RepositoryLink!;
        project.MarkSyncQueued(link.Id, now);
        project.MarkSyncStarted(link.Id, now);
        var sha = CommitSha.Create(new string('1', 40)).Value;
        project.RecordSyncSucceeded(link.Id, sha, 1, [new RepositoryBranch(link.DefaultBranch, sha, now)], now);
        var task = _h.Store.Task;
        var human = Actor.Human(_h.Store.User);
        Assert.True(task.PromoteManually(Score.Create(3).Value, human, now).IsSuccess);
        Assert.True(task.Assign(human, human, now).IsSuccess);
        Assert.True(task.Reassign(Actor.Agent(), human, null, "Do it.", BranchName.Create("work").Value, now).IsSuccess);
        var run = AgentRun.Queue(task.Id, AgentRunKind.Pipeline, 4000, RunLimits.Default, human, now).Value;
        run.Start(now);
        run.RecordFailureDetail("Edit #1 (README): SearchNotFound");
        run.Escalate(EscalationKind.Blocked, AgentRunReasons.InvalidOutput, now);
        _h.Store.Runs.Add(run);
        return run;
    }

    [Fact]
    public async Task RetryAgentRunReturns202WithNewRun()
    {
        var previous = AddRetryableRun();
        using var r = await Send(HttpMethod.Post, $"{RunPath(previous.Id.Value)}/retry", """{"additionalInstruction":"Use replaceFile."}""");
        using var j = await Body(r);
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        var id = j.RootElement.GetProperty("id").GetGuid();
        Assert.NotEqual(previous.Id.Value, id);
        Assert.EndsWith($"/api/v1/agent-runs/{id}", r.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal("Retry", j.RootElement.GetProperty("trigger").GetString());
        Assert.Equal(previous.Id.Value, j.RootElement.GetProperty("retryOf").GetGuid());
        Assert.Equal(id, Assert.Single(_h.Store.Published).Value);
    }

    [Fact]
    public async Task RetryAgentRunUnknownRunReturns404()
    {
        using var r = await Send(HttpMethod.Post, $"{RunPath(Guid.NewGuid())}/retry");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task RetryAgentRunNotRetryableReturns409RunNotRetryable()
    {
        var run = _h.Store.AddRun(terminal: true);
        using var r = await Send(HttpMethod.Post, $"{RunPath(run.Id.Value)}/retry");
        using var j = await Body(r);
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal("Agents.RunNotRetryable", j.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task RetryAgentRunInstructionTooLongReturns400()
    {
        var previous = AddRetryableRun();
        using var r = await Send(HttpMethod.Post, $"{RunPath(previous.Id.Value)}/retry", $$"""{"additionalInstruction":"{{new string('x', 4001)}}"}""");
        using var j = await Body(r);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("Validation.Failed", j.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task GetAgentRunReturnsFailureDetailTriggerRetryOf()
    {
        var previous = AddRetryableRun();
        using var r = await Send(HttpMethod.Get, RunPath(previous.Id.Value));
        using var j = await Body(r);
        Assert.Equal("Edit #1 (README): SearchNotFound", j.RootElement.GetProperty("failureDetail").GetString());
        Assert.Equal("Normal", j.RootElement.GetProperty("trigger").GetString());
        Assert.Equal(JsonValueKind.Null, j.RootElement.GetProperty("retryOf").ValueKind);
    }

    [Fact]
    public async Task QueueAnalystRunReturns409Codes()
    {
        _h.Store.Provider = null; using var r = await Send(HttpMethod.Post, $"{TaskPath}/analyst-runs"); using var j = await Body(r); Assert.Equal(HttpStatusCode.Conflict, r.StatusCode); Assert.Equal("Agents.ProviderNotConfigured", j.RootElement.GetProperty("code").GetString());
    }
    [Fact]
    public async Task QueueAnalystRunRetryModeReturns202WithRetryTrigger()
    {
        _h.Store.AddRound();
        using var r = await Send(HttpMethod.Post, $"{TaskPath}/analyst-runs", """{"mode":"retry"}""");
        using var j = await Body(r);
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Equal("Retry", j.RootElement.GetProperty("trigger").GetString());
    }

    [Fact]
    public async Task QueueAnalystRunNoBodyIsNormalMode()
    {
        using var r = await Send(HttpMethod.Post, $"{TaskPath}/analyst-runs");
        using var j = await Body(r);
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Equal("Normal", j.RootElement.GetProperty("trigger").GetString());
    }

    [Theory]
    [InlineData("""{"mode":"again"}""")]
    [InlineData("""{"mode":7}""")]
    public async Task QueueAnalystRunInvalidModeReturns400(string body)
    {
        using var r = await Send(HttpMethod.Post, $"{TaskPath}/analyst-runs", body);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(_h.Store.Runs);
    }

    [Fact]
    public async Task AnswerRefinementQuestionReturnsAnswerResult()
    {
        var round = _h.Store.AddRound(); var q = round.Questions[0]; using var r = await Send(HttpMethod.Post, $"refinement-rounds/{round.Id.Value}/questions/{q.Id.Value}/answer", """{"body":"Use OAuth."}"""); using var j = await Body(r); Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.True(j.RootElement.GetProperty("reevaluationQueued").GetBoolean()); Assert.NotNull(j.RootElement.GetProperty("run").GetProperty("id").GetString());
    }
    [Fact]
    public async Task ConfirmRefinementScoreReturns409AfterPromotion()
    {
        var round = _h.Store.AddRound(0, true, RefinementOutcome.Ready); _h.Store.Task.PromoteManually(TaskPilot.Domain.Common.ValueObjects.Score.Create(5).Value, TaskPilot.Domain.Common.ValueObjects.Actor.Human(_h.Store.User), DateTimeOffset.UtcNow); using var r = await Send(HttpMethod.Put, $"refinement-rounds/{round.Id.Value}/confirmed-score", """{"score":8}"""); using var j = await Body(r); Assert.Equal(HttpStatusCode.Conflict, r.StatusCode); Assert.Equal("Refinement.AlreadyPromoted", j.RootElement.GetProperty("code").GetString());
    }
    [Fact]
    public async Task CancelAgentRunReturns202()
    {
        var run = _h.Store.AddRun(); using var r = await Send(HttpMethod.Post, $"{RunPath(run.Id.Value)}/cancellation"); using var j = await Body(r); Assert.Equal(HttpStatusCode.Accepted, r.StatusCode); Assert.Equal("Cancelled", j.RootElement.GetProperty("status").GetString());
    }
    [Fact]
    public async Task CancelAgentRunReturns409ForTerminalRun()
    {
        var run = _h.Store.AddRun(true); using var r = await Send(HttpMethod.Post, $"{RunPath(run.Id.Value)}/cancellation"); using var j = await Body(r); Assert.Equal(HttpStatusCode.Conflict, r.StatusCode); Assert.Equal("Agents.RunNotActive", j.RootElement.GetProperty("code").GetString());
    }
    [Fact]
    public async Task GetAgentRunRetryAfterOnlyWhileActive()
    {
        var active = _h.Store.AddRun(); using var a = await Send(HttpMethod.Get, RunPath(active.Id.Value)); Assert.Equal("2", a.Headers.RetryAfter?.ToString()); var done = _h.Store.AddRun(true); using var d = await Send(HttpMethod.Get, RunPath(done.Id.Value)); Assert.Null(d.Headers.RetryAfter);
    }
    [Fact]
    public async Task ListTaskAgentRunsPaginates()
    {
        _h.Store.AddRun(); _h.Store.AddRun(); using var r1 = await Send(HttpMethod.Get, $"{TaskPath}/agent-runs?limit=1"); using var j1 = await Body(r1); Assert.Equal(1, j1.RootElement.GetProperty("items").GetArrayLength()); var cursor = j1.RootElement.GetProperty("nextCursor").GetString(); Assert.NotNull(cursor); using var r2 = await Send(HttpMethod.Get, $"{TaskPath}/agent-runs?limit=1&cursor={Uri.EscapeDataString(cursor!)}"); using var j2 = await Body(r2); Assert.Equal(1, j2.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task GetAgentRunExposesStagesProfileCyclesNextStageBaseCommit()
    {
        var run = _h.Store.AddPipelineRun(proposal: true);
        using var r = await Send(HttpMethod.Get, RunPath(run.Id.Value)); using var j = await Body(r);
        var root = j.RootElement;
        Assert.Equal("Minimal", root.GetProperty("profile").GetString()); Assert.Equal(0, root.GetProperty("reviewCycles").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("nextStage").ValueKind); Assert.Equal(new string('a', 40), root.GetProperty("baseCommit").GetString());
        Assert.Equal("work", root.GetProperty("branch").GetString()); Assert.Equal(3, root.GetProperty("stages").GetArrayLength());
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("stages")[0].GetProperty("detail").GetProperty("planner").ValueKind);
    }

    [Fact]
    public async Task GetAgentRunImplementerDetailOmitsSearchReplaceContent()
    {
        var run = _h.Store.AddPipelineRun(includeImplementer: true);
        using var r = await Send(HttpMethod.Get, RunPath(run.Id.Value)); using var j = await Body(r);
        var detail = j.RootElement.GetProperty("stages")[1].GetProperty("detail").GetProperty("implementer");
        var edit = detail.GetProperty("edits")[0]; Assert.Equal("README", edit.GetProperty("path").GetString());
        Assert.False(edit.TryGetProperty("search", out _)); Assert.False(edit.TryGetProperty("replace", out _)); Assert.False(edit.TryGetProperty("content", out _));
    }

    [Fact]
    public async Task StageDetailOfArchitectAndTesterIsMapped()
    {
        var run = _h.Store.AddFullPipelineRun();
        using var r = await Send(HttpMethod.Get, RunPath(run.Id.Value)); using var j = await Body(r);
        Assert.Equal("Full", j.RootElement.GetProperty("profile").GetString());
        var stages = j.RootElement.GetProperty("stages");
        Assert.Equal(["Planner", "Architect", "Implementer", "Reviewer", "Tester"], stages.EnumerateArray().Select(s => s.GetProperty("stage").GetString()));

        // Exactly one member is set on every stage: the one of the stage.
        foreach (var stage in stages.EnumerateArray())
        {
            var set = Assert.Single(stage.GetProperty("detail").EnumerateObject(), p => p.Value.ValueKind != JsonValueKind.Null);
            Assert.Equal(stage.GetProperty("stage").GetString(), set.Name, ignoreCase: true);
        }

        Assert.Equal("Keep the greeting on one line.", stages[1].GetProperty("detail").GetProperty("architect").GetProperty("designNotes").GetString());
        var tester = stages[4].GetProperty("detail").GetProperty("tester");
        Assert.Equal("Pass", tester.GetProperty("outcome").GetString());
        Assert.Equal("The greeting is traced.", tester.GetProperty("testSummary").GetString());
    }

    [Fact]
    public async Task ProposalCarriesTheDesignNotes()
    {
        var full = _h.Store.AddFullPipelineRun();
        using var r = await Send(HttpMethod.Get, $"{RunPath(full.Id.Value)}/proposal"); using var j = await Body(r);
        Assert.Equal("Keep the greeting on one line.", j.RootElement.GetProperty("designNotes").GetString());
        Assert.Equal("Static validation by the tester agent. No test was executed.\n\nThe greeting is traced.", j.RootElement.GetProperty("testSummary").GetString());

        var minimal = _h.Store.AddPipelineRun(proposal: true);
        using var r2 = await Send(HttpMethod.Get, $"{RunPath(minimal.Id.Value)}/proposal"); using var j2 = await Body(r2);
        Assert.Equal(string.Empty, j2.RootElement.GetProperty("designNotes").GetString());
        Assert.Equal(ChangeProposal.TestsNotExecuted, j2.RootElement.GetProperty("testSummary").GetString());
    }

    [Fact]
    public async Task ListTaskAgentRunsStagesWithoutDetail()
    {
        _h.Store.AddPipelineRun(proposal: true); using var r = await Send(HttpMethod.Get, $"{TaskPath}/agent-runs"); using var j = await Body(r);
        Assert.Equal(JsonValueKind.Null, j.RootElement.GetProperty("items")[0].GetProperty("stages")[0].GetProperty("detail").ValueKind);
    }

    [Fact]
    public async Task GetAgentRunProposalReturns200WithFilesAndDiff()
    {
        var run = _h.Store.AddPipelineRun(proposal: true); using var r = await Send(HttpMethod.Get, $"{RunPath(run.Id.Value)}/proposal"); using var j = await Body(r);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Equal("Plan", j.RootElement.GetProperty("plan").GetString());
        Assert.Equal(1, j.RootElement.GetProperty("steps").GetArrayLength()); Assert.Equal("README", j.RootElement.GetProperty("files")[0].GetProperty("path").GetString());
        Assert.Contains("+++ b/README", j.RootElement.GetProperty("diff").GetString());
    }

    [Fact]
    public async Task GetAgentRunProposalNoProposal404ProposalNotFound()
    {
        var run = _h.Store.AddRun(); using var r = await Send(HttpMethod.Get, $"{RunPath(run.Id.Value)}/proposal"); using var j = await Body(r);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode); Assert.Equal("Agents.ProposalNotFound", j.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task DownloadPatchHeadersContentTypeDispositionNosniff()
    {
        var run = _h.Store.AddPipelineRun(proposal: true); using var r = await Send(HttpMethod.Get, $"{RunPath(run.Id.Value)}/proposal/patch");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("text/x-diff", r.Content.Headers.ContentType!.ToString());
        Assert.Contains("filename=\"ALP-1-run-", r.Content.Headers.ContentDisposition!.ToString());
    }

    [Fact]
    public async Task DownloadPatchBodyIsStoredPatchUtf8NoBom()
    {
        var run = _h.Store.AddPipelineRun(proposal: true); using var r = await Send(HttpMethod.Get, $"{RunPath(run.Id.Value)}/proposal/patch");
        var bytes = await r.Content.ReadAsByteArrayAsync(); Assert.False(bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble));
        Assert.Equal("--- a/README\n+++ b/README\n@@ -1 +1 @@\n-old\n+new\n", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task DownloadPatchNoProposal404()
    {
        var run = _h.Store.AddRun(); using var r = await Send(HttpMethod.Get, $"{RunPath(run.Id.Value)}/proposal/patch");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task DownloadPatchNoAccess404()
    {
        var run = _h.Store.AddPipelineRun(proposal: true); _h.Store.CanAccess = false; using var r = await Send(HttpMethod.Get, $"{RunPath(run.Id.Value)}/proposal/patch");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task ListTaskSummariesNewestFirstPaged()
    {
        _h.Store.Task.AddSummary(Actor.Human(_h.Store.User), "older", SummaryOutcome.Completed, DateTimeOffset.UtcNow.AddMinutes(-1));
        _h.Store.Task.AddSummary(Actor.Human(_h.Store.User), "newest", SummaryOutcome.Partial, DateTimeOffset.UtcNow);
        using var r1 = await Send(HttpMethod.Get, $"{TaskPath}/summaries?limit=1"); using var j1 = await Body(r1);
        Assert.Equal("newest", j1.RootElement.GetProperty("items")[0].GetProperty("body").GetString());
        var cursor = j1.RootElement.GetProperty("nextCursor").GetString(); Assert.NotNull(cursor);
        using var r2 = await Send(HttpMethod.Get, $"{TaskPath}/summaries?limit=1&cursor={Uri.EscapeDataString(cursor!)}"); using var j2 = await Body(r2);
        Assert.Equal("older", j2.RootElement.GetProperty("items")[0].GetProperty("body").GetString());
    }

    [Fact]
    public async Task AddTaskSummaryHuman201()
    {
        using var r = await Send(HttpMethod.Post, $"{TaskPath}/summaries", """{"body":"handoff note","outcome":"Completed"}"""); using var j = await Body(r);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode); Assert.Equal("Human", j.RootElement.GetProperty("author").GetProperty("kind").GetString());
        Assert.Equal("Completed", j.RootElement.GetProperty("outcome").GetString()); Assert.Equal("handoff note", j.RootElement.GetProperty("body").GetString());
        Assert.False(r.Headers.Contains("ETag"));
    }

    [Fact]
    public async Task AddTaskSummaryEmptyOrTooLong400()
    {
        using var empty = await Send(HttpMethod.Post, $"{TaskPath}/summaries", """{"body":"","outcome":"Completed"}""");
        using var longBody = await Send(HttpMethod.Post, $"{TaskPath}/summaries", JsonSerializer.Serialize(new { body = new string('x', 4001), outcome = "Completed" }));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode); Assert.Equal(HttpStatusCode.BadRequest, longBody.StatusCode);
        // R1-03: request validation answers first, with the field named in errors.
        foreach (var r in new[] { empty, longBody }) { var json = JsonElement.Parse(await r.Content.ReadAsStringAsync()); Assert.Equal("Validation.Failed", json.GetProperty("code").GetString()); Assert.Contains(json.GetProperty("errors").EnumerateObject(), e => e.Name.Equals("body", StringComparison.OrdinalIgnoreCase)); }
    }

    [Fact]
    public async Task AddTaskSummaryOutcomeRequired400()
    {
        using var r = await Send(HttpMethod.Post, $"{TaskPath}/summaries", """{"body":"note"}"""); Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("Validation.Failed", JsonElement.Parse(await r.Content.ReadAsStringAsync()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task AddTaskSummaryNoAccess404()
    {
        _h.Store.CanAccess = false; using var r = await Send(HttpMethod.Post, $"{TaskPath}/summaries", """{"body":"note","outcome":"Completed"}""");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public void BoardActiveRunNextStageAndReviewCycles()
    {
        var active = new BoardActiveRunReadModel(Guid.NewGuid(), "Pipeline", "Running", "Reviewer", 2);
        var task = new TaskCardReadModel(Guid.NewGuid(), "ALP-1", 1, "Task", null, ActorKind.Human, _h.Store.User.Value,
            "User", ActorKind.Human, _h.Store.User.Value, TaskPilot.Domain.Tasks.TaskItems.TaskStatus.Doing, false, null, null, DateTimeOffset.UtcNow, 1m, 1, 0, 0, 0, 0, active);
        var board = new BoardReadModel(Guid.NewGuid(), "Alpha", "ALP", [new BoardColumnReadModel(TaskPilot.Domain.Tasks.TaskItems.TaskStatus.Doing, [task])]).ToBoard();
        Assert.Equal(PipelineStage.Reviewer, board.Columns.Single().Tasks.Single().ActiveRun!.NextStage);
        Assert.Equal(2, board.Columns.Single().Tasks.Single().ActiveRun!.ReviewCycles);
    }
    [Fact]
    public async Task EveryAgentOperationIsNotFoundWithoutAccess()
    {
        _h.Store.CanAccess = false; var round = _h.Store.AddRound(); var run = _h.Store.AddRun(); var calls = new[] { Send(HttpMethod.Post, $"{TaskPath}/analyst-runs"), Send(HttpMethod.Get, $"{TaskPath}/agent-runs"), Send(HttpMethod.Get, RunPath(run.Id.Value)), Send(HttpMethod.Post, $"{RunPath(run.Id.Value)}/cancellation"), Send(HttpMethod.Get, $"{TaskPath}/refinement-rounds"), Send(HttpMethod.Get, $"refinement-rounds/{round.Id.Value}"), Send(HttpMethod.Post, $"refinement-rounds/{round.Id.Value}/questions/{round.Questions[0].Id.Value}/answer", """{"body":"x"}"""), Send(HttpMethod.Put, $"refinement-rounds/{round.Id.Value}/confirmed-score", """{"score":8}""") }; foreach (var task in calls) { using var response = await task; Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); }
    }
    [Fact]
    public async Task WritesOnArchivedProjectReturn409()
    {
        var round = _h.Store.AddRound(); var ready = _h.Store.AddRound(0, true, RefinementOutcome.Ready); var run = _h.Store.AddRun(); _h.Store.Project.Archive(); var calls = new[] { Send(HttpMethod.Post, $"{TaskPath}/analyst-runs"), Send(HttpMethod.Post, $"refinement-rounds/{round.Id.Value}/questions/{round.Questions[0].Id.Value}/answer", """{"body":"x"}"""), Send(HttpMethod.Put, $"refinement-rounds/{ready.Id.Value}/confirmed-score", """{"score":8}"""), Send(HttpMethod.Post, $"{RunPath(run.Id.Value)}/cancellation") }; foreach (var task in calls) { using var response = await task; using var json = await Body(response); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); Assert.Equal("Projects.Archived", json.RootElement.GetProperty("code").GetString()); }
    }
    [Fact]
    public async Task NoAgentOperationAnswers501()
    {
        var open = _h.Store.AddRound(); var ready = _h.Store.AddRound(0, true, RefinementOutcome.Ready); var run = _h.Store.AddRun(); var calls = new[] { Send(HttpMethod.Post, $"{TaskPath}/analyst-runs"), Send(HttpMethod.Get, $"{TaskPath}/agent-runs"), Send(HttpMethod.Get, RunPath(run.Id.Value)), Send(HttpMethod.Post, $"{RunPath(run.Id.Value)}/cancellation"), Send(HttpMethod.Get, $"{TaskPath}/refinement-rounds"), Send(HttpMethod.Get, $"refinement-rounds/{open.Id.Value}"), Send(HttpMethod.Post, $"refinement-rounds/{open.Id.Value}/questions/{open.Questions[0].Id.Value}/answer", """{"body":"x"}"""), Send(HttpMethod.Put, $"refinement-rounds/{ready.Id.Value}/confirmed-score", """{"score":8}""") }; foreach (var task in calls) { using var response = await task; Assert.NotEqual(HttpStatusCode.NotImplemented, response.StatusCode); }
    }
}
