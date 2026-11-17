using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tests.Identity.Auth;

namespace TaskPilot.Domain.Tests.Identity.Users.Commands;

public class UserCommandsTests
{
    private const string Password = "correct-horse-battery";

    private static readonly DateTimeOffset Later = IdentityTestData.Now.AddHours(1);

    private readonly InMemoryUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly User _admin;
    private readonly UserCommands _sut;

    public UserCommandsTests()
    {
        _admin = IdentityTestData.InitialAdmin();
        _users.Items.Add(_admin);
        _sut = new UserCommands(_users, _unitOfWork, _hasher);
    }

    [Fact]
    public async Task ConcurrentCreateWithTheSameEmailAnswersEmailTakenNotACrash()
    {
        _unitOfWork.FailNextCheckedSaves = 1;

        var result = await _sut.CreateAsync(
            _admin.Id, "race@example.com", "Race", Password, Role.Member, IdentityTestData.Now);

        Assert.Equal(IdentityErrors.EmailTaken, result.Error);
        Assert.Equal(1, _unitOfWork.Discards);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    private User AddMember(string email = "member@example.com", string password = Password)
    {
        var member = User.Create(
            _admin, IdentityTestData.ValidEmail(email), IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(_hasher.Hash(password)), Role.Member, emailTaken: false, IdentityTestData.Now).Value;
        _users.Items.Add(member);
        return member;
    }

    private User AddSecondAdmin()
    {
        var second = User.Create(
            _admin, IdentityTestData.ValidEmail("admin2@example.com"), IdentityTestData.ValidDisplayName("Admin Two"),
            IdentityTestData.ValidPasswordHash(), Role.Admin, emailTaken: false, IdentityTestData.Now).Value;
        _users.Items.Add(second);
        return second;
    }

    private static User WithToken(User user)
    {
        user.IssueRefreshToken("hash-1", IdentityTestData.Now.AddDays(1), IdentityTestData.Now);
        return user;
    }

    // CreateUser

    [Fact]
    public async Task CreateStoresAHashedUserCreatedByTheAdmin()
    {
        var result = await _sut.CreateAsync(_admin.Id, " New@Example.com ", "New User", Password, Role.Member, Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", result.Value.Email.Value);
        Assert.Equal(Role.Member, result.Value.Role);
        Assert.True(result.Value.IsActive);
        Assert.Equal(Later, result.Value.CreatedAt);
        Assert.Equal("hash:" + Password, result.Value.PasswordHash.Value);
        Assert.Contains(result.Value, _users.Items);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task CreateCanMakeAnAdmin()
    {
        var result = await _sut.CreateAsync(_admin.Id, "boss@example.com", "Boss", Password, Role.Admin, Later);

        Assert.Equal(Role.Admin, result.Value.Role);
    }

    [Fact]
    public async Task CreateRejectsADuplicateEmailIgnoringCase()
    {
        AddMember("dup@example.com");

        var result = await _sut.CreateAsync(_admin.Id, "DUP@example.com", "Other", Password, Role.Member, Later);

        Assert.Equal(IdentityErrors.EmailTaken, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task CreateRejectsAnInvalidEmail(string? email)
    {
        var result = await _sut.CreateAsync(_admin.Id, email, "Name", Password, Role.Member, Later);

        Assert.Equal(IdentityErrors.EmailInvalid, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task CreateRejectsAnEmptyDisplayName(string? name)
    {
        var result = await _sut.CreateAsync(_admin.Id, "a@example.com", name, Password, Role.Member, Later);

        Assert.Equal(IdentityErrors.DisplayNameInvalid, result.Error);
    }

    [Fact]
    public async Task CreateRejectsADisplayNameOver100Characters()
    {
        var result = await _sut.CreateAsync(_admin.Id, "a@example.com", new string('x', 101), Password, Role.Member, Later);

        Assert.Equal(IdentityErrors.DisplayNameInvalid, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short-pass1")]
    public async Task CreateRejectsAPasswordUnder12Characters(string? password)
    {
        var result = await _sut.CreateAsync(_admin.Id, "a@example.com", "Name", password, Role.Member, Later);

        Assert.Equal(IdentityErrors.PasswordPolicy, result.Error);
    }

    [Fact]
    public async Task CreateAcceptsPasswordBoundaries()
    {
        var min = await _sut.CreateAsync(_admin.Id, "min@example.com", "Min", new string('a', 12), Role.Member, Later);
        var max = await _sut.CreateAsync(_admin.Id, "max@example.com", "Max", new string('a', 128), Role.Member, Later);
        var over = await _sut.CreateAsync(_admin.Id, "over@example.com", "Over", new string('a', 129), Role.Member, Later);

        Assert.True(min.IsSuccess);
        Assert.True(max.IsSuccess);
        Assert.Equal(IdentityErrors.PasswordPolicy, over.Error);
    }

    [Fact]
    public async Task CreateRejectsAnUndefinedRole()
    {
        var result = await _sut.CreateAsync(_admin.Id, "a@example.com", "Name", Password, (Role)99, Later);

        Assert.Equal(UserCommandErrors.RoleInvalid, result.Error);
    }

    [Fact]
    public async Task CreateFailsWhenTheActorIsUnknown()
    {
        var result = await _sut.CreateAsync(UserId.New(), "a@example.com", "Name", Password, Role.Member, Later);

        Assert.Equal(AuthErrors.Unauthenticated, result.Error);
    }

    [Fact]
    public async Task CreateFailsWhenTheActorIsNotAnAdmin()
    {
        var member = AddMember();

        var result = await _sut.CreateAsync(member.Id, "a@example.com", "Name", Password, Role.Member, Later);

        Assert.Equal(IdentityErrors.CreatorNotAdmin, result.Error);
    }

    // ChangeUserRole

    [Fact]
    public async Task ChangeRolePromotesAndRevokesEveryRefreshToken()
    {
        var member = WithToken(AddMember());

        var result = await _sut.ChangeRoleAsync(member.Id, Role.Admin, Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(Role.Admin, member.Role);
        Assert.All(member.RefreshTokens, t => Assert.True(t.IsRevoked));
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task ChangeRoleToTheSameRoleIsANoOpThatKeepsSessions()
    {
        var member = WithToken(AddMember());

        var result = await _sut.ChangeRoleAsync(member.Id, Role.Member, Later);

        Assert.True(result.IsSuccess);
        Assert.All(member.RefreshTokens, t => Assert.False(t.IsRevoked));
    }

    [Fact]
    public async Task ChangeRoleOfAnUnknownUserIsNotFound()
    {
        var result = await _sut.ChangeRoleAsync(UserId.New(), Role.Admin, Later);

        Assert.Equal(IdentityErrors.UserNotFound, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task ChangeRoleOfTheLastAdminIsRefused()
    {
        var result = await _sut.ChangeRoleAsync(_admin.Id, Role.Member, Later);

        Assert.Equal(IdentityErrors.LastAdmin, result.Error);
        Assert.Equal(Role.Admin, _admin.Role);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task SelfDemotionIsAllowedWhenAnotherAdminRemains()
    {
        AddSecondAdmin();

        var result = await _sut.ChangeRoleAsync(_admin.Id, Role.Member, Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(Role.Member, _admin.Role);
    }

    [Fact]
    public async Task ChangeRoleRejectsAnUndefinedRole()
    {
        var member = AddMember();

        var result = await _sut.ChangeRoleAsync(member.Id, (Role)99, Later);

        Assert.Equal(UserCommandErrors.RoleInvalid, result.Error);
    }

    // DeactivateUser / ReactivateUser

    [Fact]
    public async Task DeactivateMarksInactiveAndRevokesSessions()
    {
        var member = WithToken(AddMember());

        var result = await _sut.DeactivateAsync(member.Id, Later);

        Assert.True(result.IsSuccess);
        Assert.False(member.IsActive);
        Assert.All(member.RefreshTokens, t => Assert.True(t.IsRevoked));
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task DeactivateOfAnUnknownUserIsNotFound()
    {
        var result = await _sut.DeactivateAsync(UserId.New(), Later);

        Assert.Equal(IdentityErrors.UserNotFound, result.Error);
    }

    [Fact]
    public async Task DeactivateOfAnInactiveUserIsAConflict()
    {
        var member = AddMember();
        await _sut.DeactivateAsync(member.Id, Later);

        var again = await _sut.DeactivateAsync(member.Id, Later);

        Assert.Equal(IdentityErrors.UserAlreadyInactive, again.Error);
    }

    [Fact]
    public async Task DeactivateOfTheLastAdminIsRefusedEvenForSelf()
    {
        var result = await _sut.DeactivateAsync(_admin.Id, Later);

        Assert.Equal(IdentityErrors.LastAdmin, result.Error);
        Assert.True(_admin.IsActive);
    }

    [Fact]
    public async Task SelfDeactivationIsAllowedWhenAnotherAdminRemains()
    {
        AddSecondAdmin();

        var result = await _sut.DeactivateAsync(_admin.Id, Later);

        Assert.True(result.IsSuccess);
        Assert.False(_admin.IsActive);
    }

    [Fact]
    public async Task ReactivateRestoresTheUserButNotTheirSessions()
    {
        var member = WithToken(AddMember());
        await _sut.DeactivateAsync(member.Id, Later);

        var result = await _sut.ReactivateAsync(member.Id);

        Assert.True(result.IsSuccess);
        Assert.True(member.IsActive);
        Assert.All(member.RefreshTokens, t => Assert.True(t.IsRevoked));
    }

    [Fact]
    public async Task ReactivateOfAnActiveUserIsAConflict()
    {
        var member = AddMember();

        var result = await _sut.ReactivateAsync(member.Id);

        Assert.Equal(IdentityErrors.UserAlreadyActive, result.Error);
    }

    [Fact]
    public async Task ReactivateOfAnUnknownUserIsNotFound()
    {
        var result = await _sut.ReactivateAsync(UserId.New());

        Assert.Equal(IdentityErrors.UserNotFound, result.Error);
    }

    // ChangeMyPassword

    [Fact]
    public async Task ChangeMyPasswordReplacesTheHashAndRevokesEverySession()
    {
        var member = WithToken(AddMember());

        var result = await _sut.ChangeMyPasswordAsync(member.Id, Password, "a-brand-new-password", Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("hash:a-brand-new-password", member.PasswordHash.Value);
        Assert.All(member.RefreshTokens, t => Assert.True(t.IsRevoked));
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task ChangeMyPasswordWithAWrongCurrentPasswordChangesNothing()
    {
        var member = WithToken(AddMember());

        var result = await _sut.ChangeMyPasswordAsync(member.Id, "wrong-password-x", "a-brand-new-password", Later);

        Assert.Equal(IdentityErrors.CurrentPasswordIncorrect, result.Error);
        Assert.Equal("hash:" + Password, member.PasswordHash.Value);
        Assert.All(member.RefreshTokens, t => Assert.False(t.IsRevoked));
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task ChangeMyPasswordWithANullCurrentPasswordIsIncorrect()
    {
        var member = AddMember();

        var result = await _sut.ChangeMyPasswordAsync(member.Id, null, "a-brand-new-password", Later);

        Assert.Equal(IdentityErrors.CurrentPasswordIncorrect, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public async Task ChangeMyPasswordEnforcesThePolicyOnTheNewPassword(string? newPassword)
    {
        var member = AddMember();

        var result = await _sut.ChangeMyPasswordAsync(member.Id, Password, newPassword, Later);

        Assert.Equal(IdentityErrors.PasswordPolicy, result.Error);
        Assert.Equal("hash:" + Password, member.PasswordHash.Value);
    }

    [Fact]
    public async Task ChangeMyPasswordRejectsMoreThan128Characters()
    {
        var member = AddMember();

        var result = await _sut.ChangeMyPasswordAsync(member.Id, Password, new string('a', 129), Later);

        Assert.Equal(IdentityErrors.PasswordPolicy, result.Error);
    }

    [Fact]
    public async Task ChangeMyPasswordChecksTheCurrentPasswordBeforeThePolicy()
    {
        var member = AddMember();

        var result = await _sut.ChangeMyPasswordAsync(member.Id, "wrong-password-x", "short", Later);

        Assert.Equal(IdentityErrors.CurrentPasswordIncorrect, result.Error);
    }

    [Fact]
    public async Task ChangeMyPasswordOfAnUnknownCallerIsUnauthenticated()
    {
        var result = await _sut.ChangeMyPasswordAsync(UserId.New(), Password, "a-brand-new-password", Later);

        Assert.Equal(AuthErrors.Unauthenticated, result.Error);
    }

    [Fact]
    public async Task ChangeMyPasswordOfAnInactiveCallerIsRefused()
    {
        var member = AddMember();
        await _sut.DeactivateAsync(member.Id, Later);

        var result = await _sut.ChangeMyPasswordAsync(member.Id, Password, "a-brand-new-password", Later);

        Assert.Equal(IdentityErrors.UserInactive, result.Error);
    }
}
