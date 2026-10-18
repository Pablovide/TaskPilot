using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class BlockReasonTests
{
    [Fact]
    public void CreateTrimsTextAndKeepsTimestamp()
    {
        var result = BlockReason.Create("  Waiting for access  ", TaskTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Waiting for access", result.Value.Text);
        Assert.Equal(TaskTestData.Now, result.Value.At);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateWithoutTextFails(string? text)
    {
        var result = BlockReason.Create(text, TaskTestData.Now);

        Assert.Equal(TaskErrors.BlockReasonRequired, result.Error);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        Assert.Equal(
            BlockReason.Create("same", TaskTestData.Now).Value,
            BlockReason.Create("same", TaskTestData.Now).Value);
    }
}
