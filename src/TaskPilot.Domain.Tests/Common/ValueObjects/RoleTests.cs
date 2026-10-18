using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class RoleTests
{
    [Fact]
    public void RoleHasAdminAndMemberOnly()
    {
        Assert.Equal(["Member", "Admin"], Enum.GetNames<Role>());
    }

    [Fact]
    public void ActorKindHasHumanAndAgentOnly()
    {
        Assert.Equal(["Human", "Agent"], Enum.GetNames<ActorKind>());
    }
}
