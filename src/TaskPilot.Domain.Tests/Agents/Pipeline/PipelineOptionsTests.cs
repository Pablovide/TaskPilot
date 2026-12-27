using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Pipeline;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>3.8 WS0: the pipeline settings (C18) and the memory share (C17).</summary>
public sealed class PipelineOptionsTests
{
    [Fact]
    public void PipelineOptionsDefaultsAreTheC18Values()
    {
        var options = PipelineOptions.Default;

        Assert.Equal(PipelineProfile.Minimal, options.Profile);
        Assert.Equal(0.2f, options.Temperature);
        Assert.Equal(1500, options.PlannerMaxOutputTokens);
        Assert.Equal(4096, options.ImplementerMaxOutputTokens);
        Assert.Equal(1024, options.ReviewerMaxOutputTokens);
        Assert.Equal(65536, options.MaxFileBytes);
        Assert.Equal(204800, options.MaxEditBytes);
        Assert.Equal(0.4, options.RepositoryContextShare);
        Assert.Empty(options.Validate());
    }

    [Fact]
    public void FullProfileIsAccepted()
    {
        Assert.Empty((PipelineOptions.Default with { Profile = PipelineProfile.Full }).Validate());

        // The bound values reach the container as given, without the old startup refusal.
        var full = PipelineOptions.Default with { Profile = PipelineProfile.Full };
        var services = new ServiceCollection().AddPipelineAgent(full);
        Assert.Same(full, Assert.Single(services, d => d.ServiceType == typeof(PipelineOptions)).ImplementationInstance);
    }

    [Theory]
    [InlineData(0, 1024, "ArchitectMaxOutputTokens must be greater than zero.")]
    [InlineData(-1, 1024, "ArchitectMaxOutputTokens must be greater than zero.")]
    [InlineData(1500, 0, "TesterMaxOutputTokens must be greater than zero.")]
    [InlineData(1500, -1, "TesterMaxOutputTokens must be greater than zero.")]
    public void ArchitectAndTesterOutputTokensMustBePositive(int architect, int tester, string problem)
    {
        Assert.Equal((1500, 1024), (PipelineOptions.Default.ArchitectMaxOutputTokens, PipelineOptions.Default.TesterMaxOutputTokens));

        var options = PipelineOptions.Default with { ArchitectMaxOutputTokens = architect, TesterMaxOutputTokens = tester };

        Assert.Equal(problem, Assert.Single(options.Validate()));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddPipelineAgent(options));
    }

    [Theory]
    [InlineData(-0.1f, 1500, 4096, 1024, 65536, 204800, 0.4)]
    [InlineData(2.1f, 1500, 4096, 1024, 65536, 204800, 0.4)]
    [InlineData(0.2f, 0, 4096, 1024, 65536, 204800, 0.4)]
    [InlineData(0.2f, 1500, 0, 1024, 65536, 204800, 0.4)]
    [InlineData(0.2f, 1500, 4096, -1, 65536, 204800, 0.4)]
    [InlineData(0.2f, 1500, 4096, 1024, 0, 204800, 0.4)]
    [InlineData(0.2f, 1500, 4096, 1024, 65536, 0, 0.4)]
    [InlineData(0.2f, 1500, 4096, 1024, 65536, 204800, 0)]
    [InlineData(0.2f, 1500, 4096, 1024, 65536, 204800, 1)]
    public void PipelineOptionsValidateRejectsEachInvalidValue(
        float temperature, int planner, int implementer, int reviewer, int fileBytes, int editBytes, double share)
    {
        var options = new PipelineOptions
        {
            Temperature = temperature,
            PlannerMaxOutputTokens = planner,
            ImplementerMaxOutputTokens = implementer,
            ReviewerMaxOutputTokens = reviewer,
            MaxFileBytes = fileBytes,
            MaxEditBytes = editBytes,
            RepositoryContextShare = share,
        };

        Assert.Single(options.Validate());
    }

    [Fact]
    public void PipelineOptionsValidateRejectsAnUndefinedProfile()
    {
        Assert.Single((PipelineOptions.Default with { Profile = (PipelineProfile)7 }).Validate());
    }

    [Theory]
    [InlineData(0.0, false)]
    [InlineData(-0.2, false)]
    [InlineData(1.0, false)]
    [InlineData(double.NaN, false)]
    [InlineData(0.15, true)]
    [InlineData(0.5, true)]
    public void AgentRuntimeOptionsMemoryShareValidated(double share, bool valid)
    {
        Assert.Equal(0.15, AgentRuntimeOptions.Default.MemoryShare);

        var problems = (AgentRuntimeOptions.Default with { MemoryShare = share }).Validate();

        if (valid)
        {
            Assert.Empty(problems);
        }
        else
        {
            Assert.Equal("MemoryShare must be greater than 0 and less than 1.", Assert.Single(problems));
        }
    }
}
