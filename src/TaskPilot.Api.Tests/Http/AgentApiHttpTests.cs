using System.Net;
using System.Text.Json;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;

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
    [Fact]
    public async Task QueueAnalystRunReturns409Codes()
    {
        _h.Store.Provider = null; using var r = await Send(HttpMethod.Post, $"{TaskPath}/analyst-runs"); using var j = await Body(r); Assert.Equal(HttpStatusCode.Conflict, r.StatusCode); Assert.Equal("Agents.ProviderNotConfigured", j.RootElement.GetProperty("code").GetString());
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
