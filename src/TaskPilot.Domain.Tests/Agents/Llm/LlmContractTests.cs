using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Llm;

public sealed class LlmContractTests
{
    [Fact]
    public void OutputSchemaRequiresSchemaAndType()
    {
        Assert.True(LlmOutputSchema.Create("{\"type\":\"object\"}", typeof(PlannerOutput)).IsSuccess);
        Assert.True(LlmOutputSchema.Create(" ", typeof(PlannerOutput)).IsFailure);
        Assert.True(LlmOutputSchema.Create("{}", null).IsFailure);
    }

    [Fact]
    public void RepositoryContextRequestRequiresPositiveBudget()
    {
        Assert.True(RepositoryContextRequest.Create("repo", "query", 10).IsSuccess);
        Assert.True(RepositoryContextRequest.Create("repo", "query", 0).IsFailure);
    }

    [Fact]
    public async Task PortDoublesProvideAUsableSurface()
    {
        var schema = LlmOutputSchema.Create("{}", typeof(PlannerOutput)).Value;
        var request = new LlmRequest("system", [new LlmMessage(LlmMessageRole.User, "plan")], schema, 100, 0.2f);
        var client = new FakeClient();
        Assert.Equal("plan", (await client.CompleteAsync<PlannerOutput>(request, CancellationToken.None)).Value.Value.Plan);
        Assert.IsType<FakeClient>(new FakeFactory().Create(null!));
        var protector = new FakeProtector();
        Assert.Equal("secret", protector.Unprotect(protector.Protect("secret").Value).Value);
        var context = await new FakeContextProvider().GetContextAsync(RepositoryContextRequest.Create("repo", "query", 200).Value, CancellationToken.None);
        Assert.True(context.IsSuccess);
        Assert.InRange(context.Value.TokensUsed, 0, 200);
    }

    private sealed class FakeClient : ILlmClient
    {
        public Task<Result<LlmCompletion<T>>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
        {
            var value = (T)(object)new PlannerOutput("plan");
            var usage = TokenUsage.Create(2, 3).Value;
            return Task.FromResult(Result.Success(new LlmCompletion<T>(value, "{\"plan\":\"plan\"}", usage, "fake")));
        }
    }

    private sealed class FakeFactory : ILlmClientFactory
    {
        public ILlmClient Create(AiProviderConfig configuration) => new FakeClient();
    }

    private sealed class FakeProtector : ISecretProtector
    {
        public Result<EncryptedSecret> Protect(string plaintext) => EncryptedSecret.Create(plaintext);
        public Result<string> Unprotect(EncryptedSecret secret) => Result.Success(secret.Ciphertext);
    }

    private sealed class FakeContextProvider : IRepositoryContextProvider
    {
        public Task<Result<RepositoryContextResult>> GetContextAsync(RepositoryContextRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new RepositoryContextResult("bounded context", Math.Min(3, request.TokenBudget))));
    }
}
