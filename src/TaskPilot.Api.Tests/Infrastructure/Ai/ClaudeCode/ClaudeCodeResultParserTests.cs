using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Infrastructure.Ai.ClaudeCode;

namespace TaskPilot.Api.Tests.Infrastructure.Ai.ClaudeCode;

public class ClaudeCodeResultParserTests
{
    private static LlmResult<ConnectionProbeOutput> Parse(string output, int exitCode = 0, string error = "") =>
        ClaudeCodeResultParser.Parse<ConnectionProbeOutput>(
            exitCode, output, error, LlmOutputSchemas.For<ConnectionProbeOutput>(), "configured-model", 400);

    private static LlmResult<ConnectionProbeOutput> Fixture(string name, int exitCode = 0) =>
        Parse(ClaudeCodeTestSupport.Fixture(name), exitCode);

    [Fact]
    public void ParserReadsStructuredOutput()
    {
        var result = Fixture("success-structured.synth.json");

        Assert.True(result.IsSuccess);
        Assert.True(result.Completion.Value.Ok);
        Assert.False(result.Completion.UsageEstimated);
    }

    [Fact]
    public void ParserFallsBackToResultText()
    {
        var result = Fixture("success-result-text.synth.json");

        Assert.False(result.Completion.Value.Ok);
        Assert.Equal("{\"ok\":false}", result.Completion.RawText);
    }

    [Fact]
    public void ParserInvalidJsonIsInvalidOutputWithRawText()
    {
        var plain = Parse("not json at all");
        var text = Parse("{\"is_error\":false,\"result\":\"Sure! Here it is\"}");

        Assert.Equal(LlmErrors.InvalidOutput, plain.Error);
        Assert.Equal("not json at all", plain.Failure.RawText);
        Assert.Equal(LlmErrors.InvalidOutput, text.Error);
        Assert.Equal("Sure! Here it is", text.Failure.RawText);
    }

    [Fact]
    public void ParserSchemaViolationIsInvalidOutputWithDetail()
    {
        var result = Fixture("success-schema-violation.synth.json");

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.Contains("ok", result.Failure.Detail, StringComparison.Ordinal);
        Assert.Equal(0.002m, result.Failure.ReportedCostUsd);
        Assert.Equal(300, result.Failure.Usage!.Output);
    }

    [Fact]
    public void ParserNoCredentialProbeIsAuthenticationFailed()
    {
        var result = Fixture("error-no-credential.probe.json", exitCode: 1);

        Assert.Equal(LlmErrors.AuthenticationFailed, result.Error);
        Assert.Null(result.Failure.Usage);
        Assert.Null(result.Failure.ReportedCostUsd);
        Assert.Null(result.Failure.RawText);
    }

    [Fact]
    public void ParserAuthenticationFailedIsAuthenticationFailed()
    {
        Assert.Equal(LlmErrors.AuthenticationFailed, Fixture("error-authentication.synth.json", 1).Error);
        Assert.Equal(LlmErrors.AuthenticationFailed, Parse("{\"is_error\":true,\"api_error\":\"oauth_org_not_allowed\"}", 1).Error);
        Assert.Equal(LlmErrors.AuthenticationFailed, Parse("{\"is_error\":true,\"api_error\":\"billing_error\"}", 1).Error);
    }

    [Fact]
    public void ParserRateLimitIsRateLimited() => Assert.Equal(LlmErrors.RateLimited, Fixture("error-rate-limit.synth.json", 1).Error);

    [Fact]
    public void ParserOverloadedIsRateLimited() => Assert.Equal(LlmErrors.RateLimited, Fixture("error-overloaded.synth.json", 1).Error);

    [Fact]
    public void ParserModelNotFoundIsModelNotAvailable() =>
        Assert.Equal(LlmErrors.ModelNotAvailable, Fixture("error-model-not-found.synth.json", 1).Error);

    [Fact]
    public void ParserBudgetExceededIsBudgetExceeded()
    {
        var result = Fixture("error-budget.synth.json", 1);

        Assert.Equal(LlmErrors.BudgetExceeded, result.Error);
        Assert.Equal(1000, result.Failure.Usage!.Input);
        Assert.Equal(0.0123m, result.Failure.ReportedCostUsd);
        Assert.Equal("claude-haiku-4-5", result.Failure.Model);

        var text = Fixture("error-budget-result.synth.json", 1);
        Assert.Equal(LlmErrors.BudgetExceeded, text.Error);
        Assert.Equal(0.01m, text.Failure.ReportedCostUsd);
        Assert.Equal(LlmErrors.BudgetExceeded, Parse("{\"is_error\":true,\"subtype\":\"error_max_budget_usd\"}", 1).Error);
    }

    [Fact]
    public void ParserContextErrorIsContextTooLarge() =>
        Assert.Equal(LlmErrors.ContextTooLarge, Fixture("error-context.synth.json", 1).Error);

    [Fact]
    public void ParserNonZeroExitWithPlainTextIsProviderUnavailable()
    {
        Assert.Equal(LlmErrors.ProviderUnavailable, Parse("Segmentation fault", 139).Error);
        Assert.Equal(LlmErrors.ProviderNotInstalled, Parse(string.Empty, 1, "error: unknown option '--tools'").Error);
        Assert.Equal(LlmErrors.ProviderNotInstalled, Parse(string.Empty, 126).Error);
    }

    [Fact]
    public void ParserEmptyOutputIsProviderUnavailable() => Assert.Equal(LlmErrors.ProviderUnavailable, Parse(string.Empty).Error);

    [Fact]
    public void ParserIgnoresSubtypeSuccessWhenIsError()
    {
        var result = Parse("{\"subtype\":\"success\",\"is_error\":true,\"result\":\"{\\\"ok\\\":true}\"}");

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
    }

    [Fact]
    public void ParserCountsCacheTokensAsInput()
    {
        var usage = Fixture("success-structured.synth.json").Completion.Usage;

        Assert.Equal(812 + 1536, usage.Input);
        Assert.Equal(24, usage.Output);
    }

    [Fact]
    public void ParserTakesModelFromModelUsage()
    {
        Assert.Equal("claude-haiku-4-5", Fixture("success-structured.synth.json").Completion.Model);
        Assert.Equal("main", Parse(
            "{\"structured_output\":{\"ok\":true},\"modelUsage\":{\"side\":{\"outputTokens\":2},\"main\":{\"outputTokens\":90}}}")
            .Completion.Model);
    }

    [Fact]
    public void ParserFallsBackToConfiguredModel() =>
        Assert.Equal("configured-model", Fixture("success-result-text.synth.json").Completion.Model);

    [Fact]
    public void ParserReadsTotalCostUsd() =>
        Assert.Equal(0.0012345m, Fixture("success-structured.synth.json").Completion.ReportedCostUsd);

    [Fact]
    public void ParserToleratesUnknownAndMissingOptionalFields()
    {
        var result = Parse("{\"structured_output\":{\"ok\":true},\"something_new\":{\"a\":[1]},\"usage\":null}");

        Assert.True(result.IsSuccess);
        Assert.True(result.Completion.UsageEstimated);
        Assert.Equal(100, result.Completion.Usage.Input);
        Assert.Null(result.Completion.ReportedCostUsd);
    }
}
