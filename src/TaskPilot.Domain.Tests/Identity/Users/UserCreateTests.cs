using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

public class UserCreateTests
{
    private static readonly DateTimeOffset Now = IdentityTestData.Now;

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Member)]
    public void CreateByActiveAdminBuildsActiveUserAndRaisesUserCreated(Role role)
    {
        var admin = IdentityTestData.InitialAdmin();

        var result = User.Create(
            admin,
            IdentityTestData.ValidEmail("new@example.com"),
            IdentityTestData.ValidDisplayName("New User"),
            IdentityTestData.ValidPasswordHash("h"),
            role,
            emailTaken: false,
            Now);

        Assert.True(result.IsSuccess);
        var user = result.Value;
        Assert.NotEqual(default, user.Id);
        Assert.Equal("new@example.com", user.Email.Value);
        Assert.Equal("New User", user.DisplayName.Value);
        Assert.Equal("h", user.PasswordHash.Value);
        Assert.Equal(role, user.Role);
        Assert.True(user.IsActive);
        Assert.Equal(Now, user.CreatedAt);
        Assert.Empty(user.RefreshTokens);
        var created = Assert.IsType<UserCreated>(Assert.Single(user.DomainEvents));
        Assert.Equal(user.Id, created.UserId);
        Assert.Equal(admin.Id, created.CreatedBy);
        Assert.Equal(role, created.Role);
        Assert.Equal(Now, created.OccurredAt);
    }

    [Fact]
    public void CreateByMemberFails()
    {
        var admin = IdentityTestData.InitialAdmin();
        var member = IdentityTestData.UserCreatedBy(admin, Role.Member);

        var result = User.Create(
            member,
            IdentityTestData.ValidEmail("other@example.com"),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            Role.Member,
            emailTaken: false,
            Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.CreatorNotAdmin, result.Error);
    }

    [Fact]
    public void CreateByInactiveAdminFails()
    {
        var firstAdmin = IdentityTestData.InitialAdmin();
        var secondAdmin = IdentityTestData.UserCreatedBy(firstAdmin, Role.Admin, "second@example.com");
        secondAdmin.Deactivate(Now, activeAdminCount: 2);

        var result = User.Create(
            secondAdmin,
            IdentityTestData.ValidEmail("other@example.com"),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            Role.Member,
            emailTaken: false,
            Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.CreatorNotAdmin, result.Error);
    }

    [Fact]
    public void CreateEmailTakenFails()
    {
        var admin = IdentityTestData.InitialAdmin();

        var result = User.Create(
            admin,
            IdentityTestData.ValidEmail("taken@example.com"),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            Role.Member,
            emailTaken: true,
            Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.EmailTaken, result.Error);
    }

    [Fact]
    public void CreateReportsCreatorErrorBeforeEmailTaken()
    {
        var admin = IdentityTestData.InitialAdmin();
        var member = IdentityTestData.UserCreatedBy(admin);

        var result = User.Create(
            member,
            IdentityTestData.ValidEmail("taken@example.com"),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            Role.Member,
            emailTaken: true,
            Now);

        Assert.Equal(IdentityErrors.CreatorNotAdmin, result.Error);
    }

    [Fact]
    public void CreateNullCreatorThrows()
    {
        Assert.Throws<ArgumentNullException>(() => User.Create(
            null!,
            IdentityTestData.ValidEmail(),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            Role.Member,
            emailTaken: false,
            Now));
    }

    [Fact]
    public void CreateInitialAdminBuildsActiveAdminAndRaisesUserCreatedWithSelfAsCreator()
    {
        var result = User.CreateInitialAdmin(
            IdentityTestData.ValidEmail("root@example.com"),
            IdentityTestData.ValidDisplayName("Root"),
            IdentityTestData.ValidPasswordHash(),
            emailTaken: false,
            Now);

        Assert.True(result.IsSuccess);
        var user = result.Value;
        Assert.Equal(Role.Admin, user.Role);
        Assert.True(user.IsActive);
        Assert.Equal(Now, user.CreatedAt);
        var created = Assert.IsType<UserCreated>(Assert.Single(user.DomainEvents));
        Assert.Equal(user.Id, created.UserId);
        Assert.Equal(user.Id, created.CreatedBy);
        Assert.Equal(Role.Admin, created.Role);
    }

    [Fact]
    public void CreateInitialAdminEmailTakenFails()
    {
        var result = User.CreateInitialAdmin(
            IdentityTestData.ValidEmail(),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            emailTaken: true,
            Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.EmailTaken, result.Error);
    }

    [Fact]
    public void CreatedUsersGetDistinctIds()
    {
        var admin = IdentityTestData.InitialAdmin();

        var first = IdentityTestData.UserCreatedBy(admin, email: "a@example.com");
        var second = IdentityTestData.UserCreatedBy(admin, email: "b@example.com");

        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void CreateWithUndefinedRoleIsAProgrammingError()
    {
        var admin = IdentityTestData.InitialAdmin();

        Assert.Throws<ArgumentOutOfRangeException>(() => User.Create(
            admin,
            IdentityTestData.ValidEmail("new@example.com"),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(),
            (Role)99,
            emailTaken: false,
            Now));
    }
}
