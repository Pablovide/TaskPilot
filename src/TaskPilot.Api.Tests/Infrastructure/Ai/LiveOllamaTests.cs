using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai;
using Xunit.Abstractions;

namespace TaskPilot.Api.Tests.Infrastructure.Ai;

/// <summary>Skipped unless <c>TASKPILOT_OLLAMA_URL</c> is set (opt-in live tests, trait <c>LiveOllama</c>).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveOllamaFactAttribute : FactAttribute
{
    public const string UrlVariable = "TASKPILOT_OLLAMA_URL";

    public const string ModelVariable = "TASKPILOT_OLLAMA_MODEL";

    public LiveOllamaFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(UrlVariable)))
        {
            Skip = $"Set {UrlVariable} (and optionally {ModelVariable}) to run the live Ollama tests.";
        }
    }
}

[Trait("Category", "LiveOllama")]
public class LiveOllamaTests(ITestOutputHelper output)
{
    private static string Model => Environment.GetEnvironmentVariable(LiveOllamaFactAttribute.ModelVariable) is { Length: > 0 } m ? m : "qwen2.5:0.5b";

    private static ILlmClient Client(string? model = null, string? endpoint = null)
    {
        var url = endpoint ?? Environment.GetEnvironmentVariable(LiveOllamaFactAttribute.UrlVariable)!;
        var factory = new LlmClientFactory(
            new DefaultHttpClientFactory(), Options.Create(new AiOllamaOptions()), NullLoggerFactory.Instance);
        return factory.Create(AiTestSupport.Config(ProviderKind.Ollama, url, model ?? Model));
    }

    private async Task<LlmResult<T>> Run<T>(string system, string prompt, int maxTokens = 400)
    {
        var request = new LlmRequest(system, [new LlmMessage(LlmMessageRole.User, prompt)], LlmOutputSchemas.For<T>(), maxTokens, 0f);
        var result = await Client().CompleteAsync<T>(request, CancellationToken.None);
        output.WriteLine(result.IsSuccess
            ? $"OK {typeof(T).Name}: model={result.Completion.Model} usage={result.Completion.Usage.Input}/{result.Completion.Usage.Output} estimated={result.Completion.UsageEstimated} raw={result.Completion.RawText}"
            : $"FAIL {typeof(T).Name}: {result.Error.Code} detail={result.Failure.Detail} raw={result.Failure.RawText}");
        return result;
    }

    // DECISION: a small model failing a contract is evaluation data (O13), but these assertions stay on: a failure shows up in the report, it is not hidden.
    private static void AssertParsed<T>(LlmResult<T> result) =>
        Assert.True(result.IsSuccess, result.IsFailure ? $"{result.Error.Code}: {result.Failure.Detail}" : null);

    [LiveOllamaFact]
    public async Task ConnectionProbe()
    {
        var result = await Run<ConnectionProbeOutput>("You reply with JSON only.", "Reply with the JSON object {\"ok\": true}.", 16);

        AssertParsed(result);
        Assert.True(result.Completion.Value.Ok);
        Assert.False(result.Completion.UsageEstimated);
        Assert.True(result.Completion.Usage.Total > 0);
    }

    [LiveOllamaFact]
    public async Task Analyst() => AssertParsed(await Run<AnalystOutput>(
        "You refine task descriptions. Reply with JSON only: questions (array of strings), proposedScore (one of 1,2,3,5,8,13), isReady (boolean), rationale (string).",
        "Task: 'Add a logout button to the header'. Is it ready?"));

    [LiveOllamaFact]
    public async Task Planner() => AssertParsed(await Run<PlannerOutput>(
        "You plan software tasks. Reply with JSON only: plan (string), steps (array of strings), filesToRead (array of paths), filesToChange (array of paths), missingContext (null).",
        "Task: 'Add a logout button to the header'. Write a three-step plan."));

    [LiveOllamaFact]
    public async Task Architect() => AssertParsed(await Run<ArchitectOutput>(
        "You design software changes. Reply with JSON only: designNotes (string).",
        "Task: 'Add a logout button to the header'. Write short design notes."));

    [LiveOllamaFact]
    public async Task Implementer() => AssertParsed(await Run<ImplementerOutput>(
        "You write edits. Reply with JSON only: edits (array of objects with path, kind (modify, create or delete), search, replace, content; null when unused), notes (string), missingContext (null).",
        "Change the line 'int x = 1;' to 'int count = 1;' in a.cs."));

    [LiveOllamaFact]
    public async Task Reviewer() => AssertParsed(await Run<ReviewerOutput>(
        "You review patches. Reply with JSON only: outcome (one of pass, bounce, blocked), findings (array of design, pattern, or empty), rationale (string), comments (array of objects with path and note, may be empty).",
        "Review this patch: renames x to count. It looks correct."));

    [LiveOllamaFact]
    public async Task Tester() => AssertParsed(await Run<TesterOutput>(
        "You test patches. Reply with JSON only: outcome (one of pass, bounce, blocked), testSummary (string).",
        "All 12 unit tests passed after the rename."));

    [LiveOllamaFact]
    public async Task UnknownModelIsModelNotAvailable()
    {
        var request = AiTestSupport.ProbeRequest();

        var result = await Client(model: "taskpilot-no-such-model:1b").CompleteAsync<ConnectionProbeOutput>(request, CancellationToken.None);

        output.WriteLine($"unknown model -> {(result.IsFailure ? result.Error.Code : "success")}");
        Assert.Equal(LlmErrors.ModelNotAvailable, result.Error);
    }

    [LiveOllamaFact]
    public async Task InvalidModelNameIsModelNotAvailable()
    {
        var result = await Client(model: "bad model!").CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        output.WriteLine($"invalid model name -> {(result.IsFailure ? result.Error.Code : "success")}");
        Assert.Equal(LlmErrors.ModelNotAvailable, result.Error);
    }

    [LiveOllamaFact]
    public async Task UnreachableEndpointIsProviderUnavailableAndFast()
    {
        var started = DateTime.UtcNow;

        var result = await Client(endpoint: "http://127.0.0.1:9").CompleteAsync<ConnectionProbeOutput>(
            AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(30));
    }

    private sealed class DefaultHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.True(OllamaHttpClientConfigurator.TryGetEndpoint(name, out var address));
            return new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(5) })
            {
                BaseAddress = address,
                Timeout = Timeout.InfiniteTimeSpan,
            };
        }
    }
}
