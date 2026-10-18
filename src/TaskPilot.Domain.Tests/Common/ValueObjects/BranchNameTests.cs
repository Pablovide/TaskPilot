using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class BranchNameTests
{
    [Theory]
    [InlineData("main")]
    [InlineData("feature/TP-42-add-login")]
    [InlineData("release/1.2.3")]
    [InlineData("agent/tp-1")]
    public void CreateValidNameSucceeds(string name)
    {
        var result = BranchName.Create(name);

        Assert.True(result.IsSuccess);
        Assert.Equal(name, result.Value.Value);
        Assert.Equal(name, result.Value.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("@")]
    [InlineData("/lead")]
    [InlineData("trail/")]
    [InlineData("-dash")]
    [InlineData("dot.")]
    [InlineData("name.lock")]
    [InlineData("a/b.lock/c")]
    [InlineData("a..b")]
    [InlineData("a//b")]
    [InlineData("a@{b")]
    [InlineData("has space")]
    [InlineData("tab\tname")]
    [InlineData("a~b")]
    [InlineData("a^b")]
    [InlineData("a:b")]
    [InlineData("a?b")]
    [InlineData("a*b")]
    [InlineData("a[b")]
    [InlineData("a\\b")]
    [InlineData("feature/.hidden")]
    public void CreateInvalidNameFails(string? name)
    {
        var result = BranchName.Create(name);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.BranchNameInvalid, result.Error);
    }

    [Fact]
    public void CreateTooLongFails()
    {
        Assert.True(BranchName.Create(new string('a', BranchName.MaxLength)).IsSuccess);
        Assert.True(BranchName.Create(new string('a', BranchName.MaxLength + 1)).IsFailure);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        Assert.Equal(BranchName.Create("main").Value, BranchName.Create("main").Value);
        Assert.NotEqual(BranchName.Create("main").Value, BranchName.Create("dev").Value);
    }
}
