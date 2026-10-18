using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class ActorTests
{
    [Fact]
    public void HumanHasKindHumanAndUserId()
    {
        var userId = UserId.New();

        var actor = Actor.Human(userId);

        Assert.Equal(ActorKind.Human, actor.Kind);
        Assert.Equal(userId, actor.UserId);
        Assert.True(actor.IsHuman);
        Assert.False(actor.IsAgent);
    }

    [Fact]
    public void HumanWithEmptyUserIdThrows()
    {
        Assert.Throws<ArgumentException>(() => Actor.Human(default));
    }

    [Fact]
    public void AgentHasKindAgentAndNoUserId()
    {
        var actor = Actor.Agent();

        Assert.Equal(ActorKind.Agent, actor.Kind);
        Assert.Null(actor.UserId);
        Assert.True(actor.IsAgent);
        Assert.False(actor.IsHuman);
    }

    [Fact]
    public void CreateHumanWithUserIdSucceeds()
    {
        var userId = UserId.New();

        var result = Actor.Create(ActorKind.Human, userId);

        Assert.True(result.IsSuccess);
        Assert.Equal(Actor.Human(userId), result.Value);
    }

    [Fact]
    public void CreateHumanWithoutUserIdFails()
    {
        var result = Actor.Create(ActorKind.Human, null);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.ActorHumanRequiresUser, result.Error);
    }

    [Fact]
    public void CreateHumanWithEmptyUserIdFails()
    {
        var result = Actor.Create(ActorKind.Human, default(UserId));

        Assert.Equal(CommonErrors.ActorHumanRequiresUser, result.Error);
    }

    [Fact]
    public void CreateAgentWithoutUserIdSucceeds()
    {
        var result = Actor.Create(ActorKind.Agent, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(Actor.Agent(), result.Value);
    }

    [Fact]
    public void CreateAgentWithUserIdFails()
    {
        var result = Actor.Create(ActorKind.Agent, UserId.New());

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.ActorAgentForbidsUser, result.Error);
    }

    [Fact]
    public void CreateWithUnknownKindThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Actor.Create((ActorKind)99, null));
    }

    [Fact]
    public void EqualityIsByValue()
    {
        var userId = UserId.New();

        Assert.Equal(Actor.Human(userId), Actor.Human(userId));
        Assert.Equal(Actor.Agent(), Actor.Agent());
        Assert.NotEqual(Actor.Human(userId), Actor.Human(UserId.New()));
        Assert.NotEqual(Actor.Human(userId), Actor.Agent());
    }
}
