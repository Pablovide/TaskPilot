using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Providers;

public sealed class AiProviderConfigRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly UserId Admin = UserId.New();
    private static readonly Uri OllamaUrl = new("http://localhost:11434");

    private static EncryptedSecret Key() => EncryptedSecret.Create("cipher").Value;

    private static AiProviderConfig Commercial() =>
        AiProviderConfig.Configure(ProviderKind.Commercial, "model", null, Key(), 100, Admin, Role.Admin, Now).Value;

    [Fact]
    public void ConfigureWithUnknownProviderKindIsAProgrammingError()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AiProviderConfig.Configure((ProviderKind)99, "m", OllamaUrl, Key(), 10, Admin, Role.Admin, Now));
    }

    [Fact]
    public void ConfigureCommercialAcceptsAnOptionalEndpoint()
    {
        var endpoint = new Uri("https://proxy.example.com/v1");

        var result = AiProviderConfig.Configure(ProviderKind.Commercial, "m", endpoint, Key(), 10, Admin, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(endpoint, result.Value.Endpoint);
    }

    [Fact]
    public void ConfigureOllamaMayKeepAnApiKey()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Ollama, "m", OllamaUrl, Key(), 10, Admin, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value.ApiKey);
    }

    [Fact]
    public void ConfigureStoresMaxTokensPerRunAndTheConfiguringAdmin()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 4096, Admin, Role.Admin, Now).Value;

        Assert.Equal(4096, config.MaxTokensPerRun);
        Assert.Equal(Admin, config.UpdatedBy);
        Assert.Equal(ProviderKind.Commercial, config.Kind);
    }

    [Fact]
    public void ConfigureFailureRaisesNoEventBecauseNothingIsBuilt()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, Admin, Role.Member, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(AgentErrors.NotAdmin, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void UpdateWithBlankModelFailsAndKeepsState(string model)
    {
        var config = Commercial();
        config.ClearDomainEvents();

        var result = config.Update(ProviderKind.Commercial, model, null, Key(), 50, Admin, Role.Admin, Now.AddDays(1));

        Assert.Equal(AgentErrors.ModelRequired, result.Error);
        Assert.Equal("model", config.Model);
        Assert.Equal(100, config.MaxTokensPerRun);
        Assert.Equal(Now, config.UpdatedAt);
        Assert.Empty(config.DomainEvents);
    }

    [Fact]
    public void UpdateWithNonPositiveMaxTokensFailsAndKeepsState()
    {
        var config = Commercial();

        var result = config.Update(ProviderKind.Commercial, "other", null, Key(), 0, Admin, Role.Admin, Now.AddDays(1));

        Assert.Equal(AgentErrors.MaxTokensInvalid, result.Error);
        Assert.Equal("model", config.Model);
    }

    [Fact]
    public void UpdateSwitchingToOllamaWithoutEndpointFailsAndKeepsKind()
    {
        var config = Commercial();

        var result = config.Update(ProviderKind.Ollama, "llama", null, null, 100, Admin, Role.Admin, Now.AddDays(1));

        Assert.Equal(AgentErrors.EndpointRequired, result.Error);
        Assert.Equal(ProviderKind.Commercial, config.Kind);
    }

    [Fact]
    public void ConfigurationIsASingletonIdentity()
    {
        var first = Commercial();
        var second = Commercial();

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(AiProviderConfigId.Instance, second.Id);
    }
}
