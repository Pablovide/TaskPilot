using System.Net;
using System.Text.Json;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Api.Tests.Http;

/// <summary>The delivery of a run over HTTP: the run responses (G7) and <c>RetryAgentRunDelivery</c> (C9).</summary>
public sealed class AgentDeliveryHttpTests : IAsyncLifetime
{
    private AgentApiHarness _h = null!;

    public async Task InitializeAsync()
    {
        _h = await AgentApiHarness.StartAsync();
        Assert.True(_h.Store.Project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value,
            EncryptedSecret.Create("cipher").Value, Role.Admin, [], allowAgentPush: true).IsSuccess);
    }

    public async Task DisposeAsync() => await _h.DisposeAsync();

    [Fact]
    public async Task TheRunListCarriesDeliveriesInOneQuery()
    {
        var delivered = Add(d =>
        {
            Assert.True(d.RecordCommit(CommitSha.Create(new string('b', 40)).Value, DateTimeOffset.UtcNow).IsSuccess);
            Assert.True(d.MarkPushed(DateTimeOffset.UtcNow).IsSuccess);
            Assert.True(d.MarkDelivered(
                PullRequestReference.Create(12, "https://github.com/org/repo/pull/12", _h.Store.Project.RepositoryLink!.Url).Value,
                true, DateTimeOffset.UtcNow).IsSuccess);
        });
        var failed = Add(d => Assert.True(d.Fail(AgentDeliveryFailure.PermissionDenied, DateTimeOffset.UtcNow).IsSuccess));
        var pending = Add(_ => { });
        var without = _h.Store.AddRun(terminal: true);

        using var list = await SendAsync(HttpMethod.Get, $"tasks/{_h.Store.Task.Id.Value}/agent-runs");
        using var body = await BodyAsync(list);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(1, _h.Store.Deliveries.Reads);
        var byRun = body.RootElement.GetProperty("items").EnumerateArray()
            .ToDictionary(r => r.GetProperty("id").GetGuid(), r => r.GetProperty("delivery"));
        Assert.Equal(4, byRun.Count);
        Assert.Equal("Delivered", byRun[delivered.Id.Value].GetProperty("status").GetString());
        Assert.Equal("https://github.com/org/repo/pull/12", byRun[delivered.Id.Value].GetProperty("pullRequestUrl").GetString());
        Assert.Equal("PermissionDenied", byRun[failed.Id.Value].GetProperty("failureCode").GetString());
        Assert.Equal("Pending", byRun[pending.Id.Value].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, byRun[without.Id.Value].ValueKind);
    }

    [Fact]
    public async Task ARunCarriesItsDelivery()
    {
        var run = Add(_ => { });

        using var response = await SendAsync(HttpMethod.Get, $"agent-runs/{run.Id.Value}");
        using var body = await BodyAsync(response);

        var delivery = body.RootElement.GetProperty("delivery");
        Assert.Equal(("Pending", "work", "main"), (
            delivery.GetProperty("status").GetString(), delivery.GetProperty("branch").GetString(), delivery.GetProperty("targetBranch").GetString()));
    }

    [Fact]
    public async Task ADeliveryRetryAnswers202WithItsHeadersAndSendsTheNextAttempt()
    {
        var run = Add(d => Assert.True(d.Fail(AgentDeliveryFailure.PermissionDenied, DateTimeOffset.UtcNow).IsSuccess));

        using var response = await SendAsync(HttpMethod.Post, $"agent-runs/{run.Id.Value}/delivery/retry");
        using var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal($"/api/v1/agent-runs/{run.Id.Value}", response.Headers.Location?.ToString());
        Assert.Equal("2", response.Headers.RetryAfter?.ToString());
        Assert.Equal("Pending", body.RootElement.GetProperty("delivery").GetProperty("status").GetString());
        Assert.Equal([new DeliverAgentRun(_h.Store.Deliveries.Items[0].Id, 2)], _h.Store.Messages.Deliveries);
    }

    [Fact]
    public async Task ADeliveryRetryIsRefusedWithTheCodesOfTheContract()
    {
        var run = Add(_ => { });

        using var inProgress = await SendAsync(HttpMethod.Post, $"agent-runs/{run.Id.Value}/delivery/retry");
        using var problem = await BodyAsync(inProgress);
        using var unknown = await SendAsync(HttpMethod.Post, $"agent-runs/{Guid.NewGuid()}/delivery/retry");
        _h.Store.CanAccess = false;
        using var hidden = await SendAsync(HttpMethod.Post, $"agent-runs/{run.Id.Value}/delivery/retry");

        Assert.Equal((HttpStatusCode.Conflict, "Agents.DeliveryNotRetryable"), (inProgress.StatusCode, problem.RootElement.GetProperty("code").GetString()));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (unknown.StatusCode, hidden.StatusCode));
        Assert.Empty(_h.Store.Messages.Deliveries);
    }

    private static async Task<JsonDocument> BodyAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path) => _h.Client.SendAsync(_h.Request(method, path));

    private AgentRun Add(Action<AgentDelivery> change)
    {
        var run = _h.Store.AddPipelineRun(proposal: true);
        var delivery = AgentDelivery.Create(
            run.Id, _h.Store.Task.Id, _h.Store.Project.Id, _h.Store.Project.RepositoryLink!.Id, _h.Store.Project.RepositoryLink.Url, BranchName.Create("work").Value,
            BranchName.Create("main").Value, CommitSha.Create(new string('a', 40)).Value, CommitSubject.Create("ALP-1", "Task").Value,
            DateTimeOffset.UtcNow).Value;
        change(delivery);
        _h.Store.Deliveries.Items.Add(delivery);
        return run;
    }
}
