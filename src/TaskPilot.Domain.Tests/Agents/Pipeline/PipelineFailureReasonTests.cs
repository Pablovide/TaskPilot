using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Pipeline;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Tests.Agents.Runtime;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>C15, C16: every run ends terminal with a reason, with the sanitized detail, and a timeout is reported as one.</summary>
public class PipelineFailureReasonTests
{
    // F8 root cause 2: the run ended with a generic reason and the rejected attempts left no trace.
    [Fact]
    public async Task F8InvisibleReasonRegressionFailsBeforeFix()
    {
        var harness = new PipelineHarness();
        harness.Client.Then(PipelineHarness.Plan()).Then(PipelineHarness.Edit(search: "Goodbye World!"));
        var run = harness.Queue();

        await harness.ExecuteAsync(run);

        Assert.Equal("Edit #1 (README): SearchNotFound", harness.Row(run).FailureDetail);
    }

    [Fact]
    public async Task RunFailedHasFailureDetailSanitizedAndCapped()
    {
        var harness = new PipelineHarness();
        var path = "<p>/" + new string('x', 700);
        harness.Client.Then(PipelineHarness.Plan())
            .Then(new ImplementerOutput([new ProposedEdit(path, EditKind.Modify, "secret search", "secret replace", null)], "n", null));
        var run = harness.Queue();

        await harness.ExecuteAsync(run);

        var detail = harness.Row(run).FailureDetail!;
        Assert.StartsWith("Edit #1 (<p>/xxx", detail, StringComparison.Ordinal);
        Assert.InRange(detail.Length, 1, AgentRun.FailureDetailMaxLength);
        Assert.DoesNotContain("secret", detail, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', detail);
    }

    [Fact]
    public async Task ImplementerCallTimeoutEscalatesProviderTimeoutNotInvalidOutput()
    {
        var harness = new RuntimeHarness();
        var run = harness.Running(AgentRunKind.Pipeline);
        harness.Client.ThenReturn(LlmResult.Fail<TestOutput>(LlmFailure.TimedOut()));

        var result = await harness.Helper().CallAsync<TestOutput>(
            run, harness.Plan() with { Timeout = TimeSpan.FromSeconds(600) }, _ => null, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Single(harness.Client.Requests);
        Assert.Equal(EscalationKind.Blocked, result.Outcome.EscalationKind);
        Assert.Equal(AgentRunReasons.ProviderTimeout, result.Outcome.Reason);
    }

    [Fact]
    public async Task ImplementerCallCarriesItsOwnTimeout()
    {
        var harness = new PipelineHarness { Options = PipelineOptions.Default with { ImplementerTimeoutSeconds = 42 } };
        harness.Client.Then(PipelineHarness.Plan()).Then(PipelineHarness.Edit()).Then(PipelineHarness.Pass());

        await harness.RunAsync();

        Assert.Equal(TimeSpan.FromSeconds(42), Assert.Single(harness.Client.RequestsOf<ImplementerOutput>()).Timeout);
        Assert.Null(Assert.Single(harness.Client.RequestsOf<PlannerOutput>()).Timeout);
    }

    [Fact]
    public async Task ImplementerPromptFileSectionsAreLineNumbered()
    {
        var harness = new PipelineHarness();
        harness.Files.Files["README"] = new RepositoryFileState("README", FileStatus.Present, "Hello World!\r\n\r\nBye\r\n");
        harness.Client.Then(PipelineHarness.Plan()).Then(PipelineHarness.Edit()).Then(PipelineHarness.Pass());

        await harness.RunAsync();

        var user = harness.Client.RequestsOf<ImplementerOutput>()[0].Messages[0].Content;
        Assert.Contains("----- begin README -----\n1| Hello World!\n2| \n3| Bye\n----- end README -----", user, StringComparison.Ordinal);
        Assert.Contains("modify, replaceFile or delete it", user, StringComparison.Ordinal);
    }

    public static TheoryData<string, AgentRunStatus> ExitPaths() => new()
    {
        { "succeeded", AgentRunStatus.Succeeded },
        { "failed", AgentRunStatus.Failed },
        { "escalated", AgentRunStatus.Escalated },
        { "cancelled", AgentRunStatus.Cancelled },
        { "exception", AgentRunStatus.Failed },
        { "foreign-cancellation", AgentRunStatus.Failed },
    };

    [Theory]
    [MemberData(nameof(ExitPaths))]
    public async Task ExecutorEveryHandlerExitPathEndsTerminalWithReason(string path, AgentRunStatus expected)
    {
        var harness = new RuntimeHarness();
        var run = harness.Queue();
        harness.Handle((_, _) => path switch
        {
            "succeeded" => Task.FromResult(AgentRunOutcome.Succeeded()),
            "failed" => Task.FromResult(AgentRunOutcome.Failed(AgentRunReasons.Unexpected)),
            "escalated" => Task.FromResult(AgentRunOutcome.Escalated(EscalationKind.Blocked, AgentRunReasons.ProviderTimeout)),
            "cancelled" => Task.FromResult(AgentRunOutcome.Cancelled()),
            "exception" => throw new InvalidOperationException("boom"),
            _ => throw new OperationCanceledException(),
        });

        try
        {
            await harness.ExecuteAsync(run);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
        {
            // The consumer retries and then dead-letters the run (3.6 R2).
            await harness.NewExecutor().FailDeadLetteredAsync(run.Id, harness.Now, CancellationToken.None);
        }

        var row = harness.Store.Runs[run.Id];
        Assert.Equal(expected, row.Status);
        Assert.True(row.IsTerminal);
        if (expected is AgentRunStatus.Failed or AgentRunStatus.Escalated)
        {
            Assert.False(string.IsNullOrWhiteSpace(row.FailureReason));
        }
    }
}
