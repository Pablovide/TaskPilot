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
    public void PipelineOptionsValidateRejectsFullProfileWithClearMessage()
    {
        var problems = (PipelineOptions.Default with { Profile = PipelineProfile.Full }).Validate();

        var problem = Assert.Single(problems);
        Assert.Equal("Agents:Pipeline:Profile Full needs the architect and tester stages (task 9b); use Minimal.", problem);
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
