using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Agents.Llm;

public sealed class LlmErrorsTests
{
    [Fact]
    public void ModelNotAvailableIsAFailureWithItsCode()
    {
        Assert.Equal("Llm.ModelNotAvailable", LlmErrors.ModelNotAvailable.Code);
        Assert.Equal(ErrorType.Failure, LlmErrors.ModelNotAvailable.Type);
        Assert.False(string.IsNullOrWhiteSpace(LlmErrors.ModelNotAvailable.Description));
    }

    [Fact]
    public void ContextTooLargeIsAFailureWithItsCode()
    {
        Assert.Equal("Llm.ContextTooLarge", LlmErrors.ContextTooLarge.Code);
        Assert.Equal(ErrorType.Failure, LlmErrors.ContextTooLarge.Type);
        Assert.False(string.IsNullOrWhiteSpace(LlmErrors.ContextTooLarge.Description));
    }

    [Fact]
    public void ProviderNotSupportedYetCarriesTheMessageOfO1()
    {
        Assert.Equal("Llm.ProviderNotSupportedYet", LlmErrors.ProviderNotSupportedYet.Code);
        Assert.Equal(ErrorType.Failure, LlmErrors.ProviderNotSupportedYet.Type);
        Assert.Equal("The commercial provider arrives in phase 2 of task 3.5a", LlmErrors.ProviderNotSupportedYet.Description);
    }

    [Fact]
    public void ProviderNotConfiguredIsNotFound()
    {
        Assert.Equal("Agents.ProviderNotConfigured", AgentErrors.ProviderNotConfigured.Code);
        Assert.Equal(ErrorType.NotFound, AgentErrors.ProviderNotConfigured.Type);
    }

    [Fact]
    public void EveryLlmErrorHasAUniqueCode()
    {
        var codes = typeof(LlmErrors).GetFields().Select(f => ((DomainError)f.GetValue(null)!).Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, code => Assert.StartsWith("Llm.", code, StringComparison.Ordinal));
    }

    [Fact]
    public void LlmErrorsNewCodesHaveFailureTypeAndStableCodes()
    {
        DomainError[] errors = [LlmErrors.AuthenticationFailed, LlmErrors.ProviderNotInstalled, LlmErrors.BudgetExceeded];

        Assert.Equal(["Llm.AuthenticationFailed", "Llm.ProviderNotInstalled", "Llm.BudgetExceeded"], errors.Select(e => e.Code));
        Assert.All(errors, e => Assert.Equal(ErrorType.Failure, e.Type));
    }

    [Fact]
    public void AiProviderTestMessagesNewConstantsMatchContract()
    {
        Assert.Equal("The AI provider rejected the credential. Check it or create a new one.", AiProviderTestMessages.AuthenticationFailed);
        Assert.Equal("The Claude Code CLI is not installed or cannot run on this server.", AiProviderTestMessages.ProviderNotInstalled);
        Assert.Equal("The call reached the configured maximum USD per call.", AiProviderTestMessages.BudgetExceeded);
    }

    [Fact]
    public void TestMessagesAreDistinctAndSanitized()
    {
        var messages = typeof(AiProviderTestMessages).GetFields()
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.Equal(9, messages.Count);
        Assert.Equal(messages.Count, messages.Distinct().Count());
        Assert.All(messages, m => Assert.DoesNotContain("http", m, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(AiProviderTestMessages.NotSupportedYet, LlmErrors.ProviderNotSupportedYet.Description);
    }

    [Fact]
    public void TestMessagesAreListedInTheOpenApiDescription()
    {
        var admin = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "api", "modules", "admin.yaml"));

        foreach (var field in typeof(AiProviderTestMessages).GetFields().Where(f => f.IsLiteral))
        {
            Assert.Contains((string)field.GetRawConstantValue()!, admin, StringComparison.Ordinal);
        }
    }
}
