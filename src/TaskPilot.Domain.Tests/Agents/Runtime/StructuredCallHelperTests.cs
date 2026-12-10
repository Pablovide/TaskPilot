using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>R3, C3, C4 (ADR 0118): invalid-output retries with the error appended, provider backoff, immediate failures, usage
/// per attempt, cancellation and the logging levels.</summary>
public class StructuredCallHelperTests
{
    private readonly RuntimeHarness _h = new();
    private readonly AgentRun _run;

    public StructuredCallHelperTests()
    {
        _run = _h.Running();
    }

    private Task<StructuredCallResult<TestOutput>> CallAsync(
        StructuredCallHelper? helper = null, Func<TestOutput, string?>? validate = null, CancellationToken token = default) =>
        (helper ?? _h.Helper()).CallAsync(_run, _h.Plan(), validate ?? (_ => null), token);

    [Fact]
    public async Task SuccessReturnsTheValueAfterOneAttempt()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok("yes"));

        var result = await CallAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("yes", result.Value.Answer);
        Assert.Equal(1, result.Attempts);
    }

    [Fact]
    public async Task InvalidOutputRetriedTwiceWithErrorAppended()
    {
        _h.Client
            .ThenReturn(ScriptedLlmClient.Invalid("$.answer"))
            .ThenReturn(ScriptedLlmClient.Invalid("$.other"))
            .ThenReturn(ScriptedLlmClient.Ok());

        var result = await CallAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Attempts);
        var requests = _h.Client.Requests;
        Assert.Single(requests[0].Messages);
        Assert.Equal(2, requests[1].Messages.Count);
        Assert.Equal(3, requests[2].Messages.Count);
        var retry = requests[1].Messages[^1];
        Assert.Equal(LlmMessageRole.User, retry.Role);
        Assert.Contains("$.answer", retry.Content, StringComparison.Ordinal);
        Assert.Contains("$.other", requests[2].Messages[^1].Content, StringComparison.Ordinal);
        // The rejected model text is never sent back (nor logged above Debug).
        Assert.DoesNotContain(requests.SelectMany(r => r.Messages), m => m.Content.Contains("RAW-MODEL-TEXT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StructuredCallHelperPassesReportedCostOfEveryAttempt()
    {
        var usage = TaskPilot.Domain.Common.ValueObjects.TokenUsage.Create(10, 5).Value;
        _h.Client
            .ThenReturn(LlmResult.Fail<TestOutput>(LlmFailure.InvalidOutput("x", "$.answer", usage, "m", reportedCostUsd: 0.02m)))
            .ThenReturn(LlmResult.Success(new LlmCompletion<TestOutput>(new TestOutput("ok"), "{}", usage, "m", ReportedCostUsd: 0.03m)));

        var result = await CallAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0.05m, _run.ReportedCostUsd);
    }

    [Fact]
    public async Task ThirdInvalidOutputEscalatesBlocked()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Invalid());

        var result = await CallAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(3, result.Attempts);
        Assert.Equal(3, _h.Client.Requests.Count);
        Assert.Equal(AgentRunOutcomeKind.Escalated, result.Outcome.Kind);
        Assert.Equal(EscalationKind.Blocked, result.Outcome.EscalationKind);
        Assert.Equal("The model output was invalid after 3 attempts.", result.Outcome.Reason);
    }

    [Fact]
    public async Task ValidationFailureCountsAsInvalidOutput()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok("bad")).ThenReturn(ScriptedLlmClient.Ok("good"));

        var result = await CallAsync(validate: o => o.Answer == "good" ? null : "IsReady=true requires zero questions.");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Attempts);
        Assert.Contains("IsReady=true requires zero questions.", _h.Client.Requests[1].Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal(["ValidationFailed", "Success"], _h.Log.Calls.Select(c => c.Outcome));
    }

    [Fact]
    public async Task ValidationFailingThreeTimesEscalatesBlocked()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok("bad"));

        var result = await CallAsync(validate: _ => "Too many questions.");

        Assert.Equal(EscalationKind.Blocked, result.Outcome.EscalationKind);
        Assert.Equal(3, _h.Client.Requests.Count);
    }

    [Fact]
    public async Task ProviderUnavailableRetriedWithBackoff2And8Seconds()
    {
        var delays = new List<TimeSpan>();
        _h.Client
            .ThenReturn(ScriptedLlmClient.Fail(LlmErrors.ProviderUnavailable))
            .ThenReturn(ScriptedLlmClient.Fail(LlmErrors.ProviderUnavailable))
            .ThenReturn(ScriptedLlmClient.Ok());

        var result = await CallAsync(_h.Helper(delays));

        Assert.True(result.IsSuccess);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8)], delays);
    }

    [Fact]
    public async Task ProviderUnavailableFailsAfterTwoRetries()
    {
        var delays = new List<TimeSpan>();
        _h.Client.ThenReturn(ScriptedLlmClient.Fail(LlmErrors.ProviderUnavailable));

        var result = await CallAsync(_h.Helper(delays));

        Assert.Equal(AgentRunOutcomeKind.Failed, result.Outcome.Kind);
        Assert.Equal("The AI provider is unavailable.", result.Outcome.Reason);
        Assert.Equal(3, _h.Client.Requests.Count);
        Assert.Equal(2, delays.Count);
    }

    [Fact]
    public async Task RateLimitedFailsAfterTwoRetries()
    {
        var delays = new List<TimeSpan>();
        _h.Client.ThenReturn(ScriptedLlmClient.Fail(LlmErrors.RateLimited));

        var result = await CallAsync(_h.Helper(delays));

        Assert.Equal(AgentRunOutcomeKind.Failed, result.Outcome.Kind);
        Assert.Equal("The AI provider rate limited the run.", result.Outcome.Reason);
        Assert.Equal(3, _h.Client.Requests.Count);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8)], delays);
    }

    [Fact]
    public async Task ModelNotAvailableFailsAtOnce()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Fail(LlmErrors.ModelNotAvailable));

        var result = await CallAsync();

        Assert.Equal("The configured model is not available.", result.Outcome.Reason);
        Assert.Single(_h.Client.Requests);
    }

    [Theory]
    [InlineData("Llm.AuthenticationFailed", "The AI provider rejected the credential.")]
    [InlineData("Llm.ProviderNotInstalled", "The AI provider is not installed on this server.")]
    [InlineData("Llm.BudgetExceeded", "The call reached the maximum USD per call.")]
    public async Task ClaudeCodeCliErrorsFailAtOnceWithSpecificReason(string code, string reason)
    {
        var error = code switch
        {
            "Llm.AuthenticationFailed" => LlmErrors.AuthenticationFailed,
            "Llm.ProviderNotInstalled" => LlmErrors.ProviderNotInstalled,
            _ => LlmErrors.BudgetExceeded,
        };
        _h.Client.ThenReturn(ScriptedLlmClient.Fail(error));

        var result = await CallAsync();

        Assert.Equal(reason, result.Outcome.Reason);
        Assert.Single(_h.Client.Requests);
    }

    [Fact]
    public async Task ContextTooLargeFailsAtOnce()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Fail(LlmErrors.ContextTooLarge));

        var result = await CallAsync();

        Assert.Equal("The request is too large for the model context window.", result.Outcome.Reason);
        Assert.Single(_h.Client.Requests);
    }

    [Theory]
    [InlineData("Llm.ProviderNotSupportedYet")]
    [InlineData("Llm.InvalidRequest")]
    public async Task OtherProviderErrorsFailAtOnce(string code)
    {
        var error = code == LlmErrors.InvalidRequest.Code ? LlmErrors.InvalidRequest : LlmErrors.ProviderNotSupportedYet;
        _h.Client.ThenReturn(ScriptedLlmClient.Fail(error));

        var result = await CallAsync();

        Assert.Equal("The AI provider cannot run this request.", result.Outcome.Reason);
        Assert.Single(_h.Client.Requests);
    }

    [Fact]
    public async Task UsageAddedForEveryAttempt()
    {
        _h.Client
            .ThenReturn(ScriptedLlmClient.Invalid(input: 100, output: 10))
            .ThenReturn(ScriptedLlmClient.Fail(LlmErrors.ProviderUnavailable))
            .ThenReturn(ScriptedLlmClient.Ok(input: 200, output: 20, model: "model-b"));

        var result = await CallAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(330, _run.TokenUsage.Total);
        Assert.Equal("model-b", _run.Model);
        // One commit per attempt, whether the attempt reported usage or not.
        Assert.Equal(3, _h.Store.Commits);
    }

    [Fact]
    public async Task CancellationPropagates()
    {
        _h.Client.ThenHang();
        using var cancel = new CancellationTokenSource();

        var call = CallAsync(token: cancel.Token);
        await Eventually.TrueAsync(() => _h.Client.Requests.Count == 1, "the call started");
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    [Fact]
    public async Task CancellationBeforeACallMakesNoCall()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CallAsync(token: cancel.Token));
        Assert.Empty(_h.Client.Requests);
    }

    [Fact]
    public async Task LogsNoPromptAtInformation()
    {
        const string secretTask = "TASK-TEXT-SECRET-4411";
        _h.Client.ThenReturn(ScriptedLlmClient.Invalid(raw: "RAW-OUTPUT-SECRET-77")).ThenReturn(ScriptedLlmClient.Ok());

        await _h.Helper().CallAsync<TestOutput>(_run, _h.Plan(task: secretTask), _ => null, CancellationToken.None);

        Assert.Equal(2, _h.Log.Calls.Count);
        var first = _h.Log.Calls[0];
        Assert.Equal((_run.Id, 1, "test-model", "InvalidOutput"), (first.RunId, first.Attempt, first.Model, first.Outcome));
        Assert.Equal(15, first.Usage!.Total);
        Assert.Equal("Success", _h.Log.Calls[1].Outcome);
        Assert.DoesNotContain(_h.Log.Lines, l => l.Contains(secretTask, StringComparison.Ordinal) || l.Contains("RAW-OUTPUT", StringComparison.Ordinal));
        // Prompt and output text only reach Detail (Debug, written only in Development by the adapter).
        Assert.Contains(_h.Log.Details, d => d.Contains(secretTask, StringComparison.Ordinal));
        Assert.Contains("RAW-OUTPUT-SECRET-77", _h.Log.Details);
    }

    [Fact]
    public async Task TemplateIdRecorded()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());

        await CallAsync();

        Assert.Equal("test.v1", _run.PromptTemplate);
    }
}
