using Microsoft.Extensions.Configuration;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure.Ai.Pricing;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class ConfigLlmPricingTests
{
    private static ConfigLlmPricing Pricing(params (string Key, string? Value)[] values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build());

    /// <summary>The two settings of one list entry: <c>Ai:Pricing:Models:&lt;index&gt;:*</c>.</summary>
    private static (string, string?)[] Entry(int index, string model, string? input, string? output) =>
    [
        ($"Ai:Pricing:Models:{index}:Model", model),
        ($"Ai:Pricing:Models:{index}:InputPerMTokUsd", input),
        ($"Ai:Pricing:Models:{index}:OutputPerMTokUsd", output),
    ];

    private static TokenUsage Usage(long input, long output) => TokenUsage.Create(input, output).Value;

    private static readonly (string, string?)[] Claude = Entry(0, "claude-sonnet-5-5", "3", "15");

    [Fact]
    public void OllamaIsAlwaysFree()
    {
        var pricing = Pricing(Entry(0, "qwen2.5:3b", "99", "99"));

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
        var odd = Pricing(Entry(0, "m", "0.0000001", "0"))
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
        var pricing = Pricing(("Ai:Pricing:Models:0:Model", "m"), ("Ai:Pricing:Models:0:InputPerMTokUsd", "3"));

        Assert.Null(pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(10, 10)));
    }

    [Theory]
    [InlineData("abc", "1")]
    [InlineData("-1", "1")]
    [InlineData("1", "-0.5")]
    [InlineData("", "1")]
    public void InvalidOrNegativePriceIsUnknown(string input, string output)
    {
        var pricing = Pricing(Entry(0, "m", input, output));

        Assert.Null(pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(10, 10)));
    }

    [Fact]
    public void ModelNameIsMatchedIgnoringCase() =>
        Assert.NotNull(Pricing(Claude).EstimateCostUsd(ProviderKind.Commercial, "CLAUDE-SONNET-5-5", Usage(10, 10)));

    [Fact]
    public void ModelNameWithColonAndDotIsAddressable()
    {
        var pricing = Pricing(Entry(0, "claude-sonnet-5-5", "3", "15").Concat(Entry(1, "vendor.model:3b-instruct", "1", "2")).ToArray());

        Assert.Equal(3m, pricing.EstimateCostUsd(ProviderKind.Commercial, "vendor.model:3b-instruct", Usage(1_000_000, 1_000_000)));
        Assert.Equal(18m, pricing.EstimateCostUsd(ProviderKind.Commercial, "claude-sonnet-5-5", Usage(1_000_000, 1_000_000)));
    }

    [Fact]
    public void ModelMatchIsExactNotAPrefix() =>
        Assert.Null(Pricing(Entry(0, "vendor:3b", "1", "1")).EstimateCostUsd(ProviderKind.Commercial, "vendor:3b-instruct", Usage(10, 10)));

    [Fact]
    public void TheFirstEntryOfAModelWins()
    {
        var pricing = Pricing(Entry(0, "m", "1", "1").Concat(Entry(1, "M", "9", "9")).ToArray());

        Assert.Equal(2m, pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(1_000_000, 1_000_000)));
    }

    [Fact]
    public void ResultStaysInsideTheActivityRange()
    {
        var pricing = Pricing(Entry(0, "m", "79228162514264337593543950335", "0"));

        Assert.Null(pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(long.MaxValue / 2, 0)));
    }

    [Fact]
    public void ConfigurationReloadsApply()
    {
        var source = Entry(0, "m", "1", "1").ToDictionary(e => e.Item1, e => e.Item2);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(source).Build();
        var pricing = new ConfigLlmPricing(configuration);
        Assert.Equal(2m, pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(1_000_000, 1_000_000)));

        configuration["Ai:Pricing:Models:0:OutputPerMTokUsd"] = "3";

        Assert.Equal(4m, pricing.EstimateCostUsd(ProviderKind.Commercial, "m", Usage(1_000_000, 1_000_000)));
    }

    [Fact]
    public void EnvironmentStyleKeysResolve()
    {
        // Ai__Pricing__Models__0__Model arrives as Ai:Pricing:Models:0:Model; the model value may carry ':' and '.'.
        var environment = new Dictionary<string, string?>
        {
            ["Ai__Pricing__Models__0__Model"] = "vendor.haiku:5-5",
            ["Ai__Pricing__Models__0__InputPerMTokUsd"] = "1",
            ["Ai__Pricing__Models__0__OutputPerMTokUsd"] = "5",
        };
        var prior = environment.ToDictionary(e => e.Key, e => Environment.GetEnvironmentVariable(e.Key));
        try
        {
            foreach (var (key, value) in environment)
            {
                Environment.SetEnvironmentVariable(key, value);
            }

            var pricing = new ConfigLlmPricing(new ConfigurationBuilder().AddEnvironmentVariables().Build());

            Assert.Equal(6m, pricing.EstimateCostUsd(ProviderKind.Commercial, "vendor.haiku:5-5", Usage(1_000_000, 1_000_000)));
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
