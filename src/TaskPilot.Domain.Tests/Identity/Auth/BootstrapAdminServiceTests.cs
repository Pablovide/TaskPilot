using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Domain.Tests.Identity.Auth;

public class BootstrapAdminServiceTests
{
    private readonly InMemoryUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeClock _clock = new(IdentityTestData.Now);

    private BootstrapAdminService Bootstrap() => new(_users, _unitOfWork, _hasher);

    [Fact]
    public async Task BootstrapCreatesTheAdminWithAHashedPassword()
    {
        var result = await Bootstrap().EnsureAdminAsync("Admin@Example.com", "dev-password", _clock.Now);

        Assert.Equal(BootstrapAdminOutcome.Created, result.Value);
        var admin = Assert.Single(_users.Items);
        Assert.Equal(Role.Admin, admin.Role);
        Assert.Equal("admin@example.com", admin.Email.Value);
        Assert.Equal("hash:dev-password", admin.PasswordHash.Value);
    }

    [Fact]
    public async Task BootstrapIsIdempotent()
    {
        await Bootstrap().EnsureAdminAsync("admin@example.com", "dev-password", _clock.Now);

        var again = await Bootstrap().EnsureAdminAsync("other@example.com", "another-password", _clock.Now);

        Assert.Equal(BootstrapAdminOutcome.AlreadyExists, again.Value);
        Assert.Single(_users.Items);
    }

    [Theory]
    [InlineData("not-an-email", "pw")]
    [InlineData("admin@example.com", "")]
    public async Task BootstrapRejectsInvalidConfiguration(string email, string password)
    {
        var result = await Bootstrap().EnsureAdminAsync(email, password, _clock.Now);

        Assert.True(result.IsFailure);
        Assert.Empty(_users.Items);
    }

    [Fact]
    public async Task BootstrapFailsWhenTheEmailBelongsToANonAdmin()
    {
        var admin = IdentityTestData.InitialAdmin("root@example.com");
        var member = IdentityTestData.UserCreatedBy(admin, email: "admin@example.com");
        admin.Deactivate(IdentityTestData.Now, activeAdminCount: 2);
        _users.Items.AddRange([admin, member]);

        var result = await Bootstrap().EnsureAdminAsync("admin@example.com", "pw", _clock.Now);

        Assert.Equal(IdentityErrors.EmailTaken, result.Error);
    }
}
