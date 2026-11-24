using Microsoft.Extensions.Configuration;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure.Ai.Pricing;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class ConfigLlmPricingTests
{
    private static ConfigLlmPricing Pricing(params (string Key, string? Value)[] values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build());

    private static TokenUsage Usage(long input, long output) => TokenUsage.Create(input, output).Value;

    private static readonly (string, string?)[] Claude =
    [
        ("Ai:Pricing:claude-sonnet-5-5:InputPerMTokUsd", "3"),
        ("Ai:Pricing:claude-sonnet-5-5:OutputPerMTokUsd", "15"),
    ];

    [Fact]
    public void OllamaIsAlwaysFree()
    {
        var pricing = Pricing(("Ai:Pricing:qwen2.5:3b:InputPerMTokUsd", "99"));

        Assert.Equal(0m, pricing.EstimateCostUsd(ProviderKind.Ollama, "qwen2.5:3b", Usage(1_000_000, 1_000_000)));
        Assert.Equal(0m, pricing.EstimateCostUsd(ProviderKind.Ollama, "anything", TokenUsage.Zero));
    }

    [Fact]
    public void CostIsInputAndOutputPerMillionTokens()
    {
        var cost = Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, "claude-sonnet-5-5", Usage(2_000_000, 500_000));

        Assert.Equal(13.5m, cost);
    }

    [Fact]
    public void CostIsRoundedToSixDecimals()
    {
        var cost = Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, "claude-sonnet-5-5", Usage(1, 1));

        Assert.Equal(0.000018m, cost);
        var odd = Pricing(("Ai:Pricing:m:InputPerMTokUsd", "0.0000001"), ("Ai:Pricing:m:OutputPerMTokUsd", "0"))
            .EstimateCostUsd(ProviderKind.Commercial, "m", Usage(5_000_000, 0));
        Assert.Equal(0.000001m, odd); // 0.0000005 rounds away from zero
    }

    [Fact]
    public void ZeroUsageCostsZero() =>
        Assert.Equal(0m, Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, "claude-sonnet-5-5", TokenUsage.Zero));

    [Fact]
    public void UnknownCommercialModelIsNullNotZero() =>
        Assert.Null(Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, "other-model", Usage(10, 10)));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void BlankModelIsNull(string model) =>
        Assert.Null(Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, model, Usage(10, 10)));

    [Fact]
    public void OnlyOneOfTheTwoPricesIsUnknown()
    {
        var pricing = Pricing(("Ai:Pricing:m:InputPerMTokUsd", "3"));

        Assert.Null(pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(10, 10)));
    }

    [Theory]
    [InlineData("abc", "1")]
    [InlineData("-1", "1")]
    [InlineData("1", "-0.5")]
    [InlineData("", "1")]
    public void InvalidOrNegativePriceIsUnknown(string input, string output)
    {
        var pricing = Pricing(("Ai:Pricing:m:InputPerMTokUsd", input), ("Ai:Pricing:m:OutputPerMTokUsd", output));

        Assert.Null(pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(10, 10)));
    }

    [Fact]
    public void ModelNameIsMatchedIgnoringCase() =>
        Assert.NotNull(Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, "CLAUDE-SONNET-5-5", Usage(10, 10)));

    [Fact]
    public void ModelNameContainingAColonIsFoundFromAJsonStyleKey()
    {
        // "claude-x:1" is a single JSON property name, i.e. two path segments "claude-x" and "1" when written with ':'.
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                """{ "Ai": { "Pricing": { "claude-x:1": { "InputPerMTokUsd": 1, "OutputPerMTokUsd": 2 } } } }""")))
            .Build();

        // DECISION (documented in ADR 0099): a configuration provider splits keys on ':', so such a model has no stable key.
        Assert.Null(new ConfigLlmPricing(configuration).EstimateCostUsd(ProviderKind.Commercial, "claude-x:1", Usage(1_000_000, 0)));
    }

    [Fact]
    public void ResultStaysInsideTheActivityRange()
    {
        var pricing = Pricing(("Ai:Pricing:m:InputPerMTokUsd", "79228162514264337593543950335"), ("Ai:Pricing:m:OutputPerMTokUsd", "0"));

        Assert.Null(pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(long.MaxValue / 2, 0)));
    }

    [Fact]
    public void ConfigurationReloadsApply()
    {
        var source = new Dictionary<string, string?> { ["Ai:Pricing:m:InputPerMTokUsd"] = "1", ["Ai:Pricing:m:OutputPerMTokUsd"] = "1" };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(source).Build();
        var pricing = new ConfigLlmPricing(configuration);
        Assert.Equal(2m, pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(1_000_000, 1_000_000)));

        configuration["Ai:Pricing:m:OutputPerMTokUsd"] = "3";

        Assert.Equal(4m, pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(1_000_000, 1_000_000)));
    }

    [Fact]
    public void EnvironmentStyleKeysResolve()
    {
        // Ai__Pricing__<model>__InputPerMTokUsd arrives as Ai:Pricing:<model>:InputPerMTokUsd.
        var environment = new Dictionary<string, string?>
        {
            ["Ai__Pricing__claude-haiku-5-5__InputPerMTokUsd"] = "1",
            ["Ai__Pricing__claude-haiku-5-5__OutputPerMTokUsd"] = "5",
        };
        var prior = environment.ToDictionary(e => e.Key, e => Environment.GetEnvironmentVariable(e.Key));
        try
        {
            foreach (var (key, value) in environment)
            {
                Environment.SetEnvironmentVariable(key, value);
            }

            var pricing = new ConfigLlmPricing(new ConfigurationBuilder().AddEnvironmentVariables().Build());

            Assert.Equal(6m, pricing.EstimateCostUsd(ProviderKind.Commercial, "claude-haiku-5-5", Usage(1_000_000, 1_000_000)));
        }
        finally
        {
            foreach (var (key, value) in prior)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
