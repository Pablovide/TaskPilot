namespace TaskPilot.Domain.Tests.Common.Primitives;

public class EntityTests
{
    [Fact]
    public void SameIdAndTypeAreEqual()
    {
        var a = new TestEntity(1);
        var b = new TestEntity(1);

        Assert.True(a.Equals(b));
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void DifferentIdAreNotEqual()
    {
        var a = new TestEntity(1);
        var b = new TestEntity(2);

        Assert.False(a.Equals(b));
        Assert.True(a != b);
    }

    [Fact]
    public void SameIdDifferentTypeAreNotEqual()
    {
        var a = new TestEntity(1);
        var b = new OtherTestEntity(1);

        Assert.False(a.Equals(b));
        Assert.False(a.Equals((object)b));
    }

    [Fact]
    public void ComparisonWithNullIsNotEqual()
    {
        var a = new TestEntity(1);
        TestEntity? none = null;

        Assert.False(a.Equals(none));
        Assert.False(a.Equals((object?)null));
        Assert.True(a != none);
        Assert.True(none != a);
        Assert.True(none == null);
    }

    [Fact]
    public void ObjectEqualsUsesIdentityOfEntity()
    {
        object a = new TestEntity(5);

        Assert.True(a.Equals(new TestEntity(5)));
        Assert.False(a.Equals("5"));
    }

    [Fact]
    public void IdIsExposed()
    {
        Assert.Equal(new TestId(7), new TestEntity(7).Id);
    }
}
