using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Primitives;

internal sealed class TestEntity : Entity<TestId>
{
    public TestEntity(int id)
        : base(new TestId(id))
    {
    }
}
