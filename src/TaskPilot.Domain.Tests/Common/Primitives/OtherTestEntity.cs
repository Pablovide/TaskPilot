using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Primitives;

internal sealed class OtherTestEntity : Entity<TestId>
{
    public OtherTestEntity(int id)
        : base(new TestId(id))
    {
    }
}
