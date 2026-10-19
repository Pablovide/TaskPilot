using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Providers;

public sealed class AiProviderConfigTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly UserId Admin = UserId.New();
    private static readonly Uri OllamaUrl = new("http://localhost:11434");

    private static EncryptedSecret Key() => EncryptedSecret.Create("cipher").Value;

    [Fact]
    public void ConfigureCommercialSucceedsWithApiKey()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, " gpt ", null, Key(), 1000, Admin, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        var config = result.Value;
        Assert.Equal(AiProviderConfigId.Instance, config.Id);
        Assert.Equal("gpt", config.Model);
        Assert.Equal(1000, config.MaxTokensPerRun);
        Assert.Equal(Admin, config.UpdatedBy);
        Assert.Equal(Now, config.UpdatedAt);
        Assert.NotNull(config.ApiKey);
    }

    [Fact]
    public void ConfigureRaisesChangedEvent()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, Admin, Role.Admin, Now).Value;

        var raised = Assert.IsType<AiProviderConfigChanged>(Assert.Single(config.DomainEvents));
        Assert.Equal(Admin, raised.UpdatedBy);
        Assert.Equal(Now, raised.OccurredAt);
        Assert.Equal(Actor.Human(Admin), raised.Actor);
    }

    [Fact]
    public void ConfigureOllamaSucceedsWithEndpointAndNoKey()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Ollama, "llama", OllamaUrl, null, 10, Admin, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(OllamaUrl, result.Value.Endpoint);
        Assert.Null(result.Value.ApiKey);
    }

    [Fact]
    public void ConfigureFailsWhenActorIsNotAdmin()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, Admin, Role.Member, Now);

        Assert.Equal(AgentErrors.NotAdmin, result.Error);
    }

    [Fact]
    public void ConfigureFailsWhenActorIdIsEmpty()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, default, Role.Admin, Now);

        Assert.Equal(AgentErrors.UserRequired, result.Error);
    }

    [Fact]
    public void ConfigureFailsForCommercialWithoutApiKey()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, null, 10, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
    }

    [Fact]
    public void ConfigureFailsForOllamaWithoutEndpoint()
    {
        var result = AiProviderConfig.Configure(ProviderKind.Ollama, "m", null, null, 10, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.EndpointRequired, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ConfigureFailsWhenModelIsBlank(string? model)
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, model, null, Key(), 10, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.ModelRequired, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ConfigureFailsWhenMaxTokensIsNotPositive(int maxTokens)
    {
        var result = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), maxTokens, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.MaxTokensInvalid, result.Error);
    }

    [Fact]
    public void ConfigureFailsWhenEndpointIsNotHttp()
    {
        var result = AiProviderConfig.Configure(
            ProviderKind.Ollama, "m", new Uri("ftp://host/x"), null, 10, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.EndpointInvalid, result.Error);
    }

    [Fact]
    public void ConfigureFailsWhenEndpointIsRelative()
    {
        var result = AiProviderConfig.Configure(
            ProviderKind.Ollama, "m", new Uri("/relative", UriKind.Relative), null, 10, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.EndpointInvalid, result.Error);
    }

    [Fact]
    public void UpdateReplacesValuesAndRaisesEvent()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, Admin, Role.Admin, Now).Value;
        config.ClearDomainEvents();
        var other = UserId.New();
        var later = Now.AddHours(1);

        var result = config.Update(ProviderKind.Ollama, "llama", OllamaUrl, null, 99, other, Role.Admin, later);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProviderKind.Ollama, config.Kind);
        Assert.Equal("llama", config.Model);
        Assert.Equal(OllamaUrl, config.Endpoint);
        Assert.Null(config.ApiKey);
        Assert.Equal(99, config.MaxTokensPerRun);
        Assert.Equal(other, config.UpdatedBy);
        Assert.Equal(later, config.UpdatedAt);
        Assert.IsType<AiProviderConfigChanged>(Assert.Single(config.DomainEvents));
    }

    [Fact]
    public void UpdateFailsForMemberAndLeavesStateUnchanged()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, Admin, Role.Admin, Now).Value;
        config.ClearDomainEvents();

        var result = config.Update(ProviderKind.Commercial, "other", null, Key(), 50, UserId.New(), Role.Member, Now.AddDays(1));

        Assert.Equal(AgentErrors.NotAdmin, result.Error);
        Assert.Equal("m", config.Model);
        Assert.Equal(10, config.MaxTokensPerRun);
        Assert.Equal(Admin, config.UpdatedBy);
        Assert.Empty(config.DomainEvents);
    }

    [Fact]
    public void UpdateFailsWhenSwitchingToCommercialWithoutKey()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Ollama, "m", OllamaUrl, null, 10, Admin, Role.Admin, Now).Value;

        var result = config.Update(ProviderKind.Commercial, "m", OllamaUrl, null, 10, Admin, Role.Admin, Now);

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
        Assert.Equal(ProviderKind.Ollama, config.Kind);
    }

    [Fact]
    public void ApiKeyDoesNotExposeCiphertextInToString()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Commercial, "m", null, Key(), 10, Admin, Role.Admin, Now).Value;

        Assert.DoesNotContain("cipher", config.ApiKey!.ToString(), StringComparison.Ordinal);
    }
}
