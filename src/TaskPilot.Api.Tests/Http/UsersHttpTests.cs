using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Admin;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Identity;
using TaskPilot.Api.Controllers.Admin;
using TaskPilot.Api.Controllers.Identity;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Queries;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Identity.Auth;

namespace TaskPilot.Api.Tests.Http;

/// <summary>The cookie clearing of ChangeMyPassword and the error mappings of the user operations (task 3.2, WS1).</summary>
public class UsersHttpTests
{
    private const string Password = "correct-horse-battery";

    private readonly InMemoryUserRepository _users = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeClock _clock = new(IdentityTestData.Now);
    private readonly User _admin = IdentityTestData.InitialAdmin();
    private readonly User _member;
    private readonly UserCommands _commands;

    public UsersHttpTests()
    {
        _member = User.Create(
            _admin, IdentityTestData.ValidEmail("member@example.com"), IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(_hasher.Hash(Password)), Role.Member, emailTaken: false, IdentityTestData.Now).Value;
        _users.Items.AddRange([_admin, _member]);
        _commands = new UserCommands(_users, new FakeUnitOfWork(), _hasher);
    }

    private static DefaultHttpContext Http()
    {
        var services = new ServiceCollection().AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    private MeController Me(DefaultHttpContext http, User caller, bool development = false) =>
        new(
            new AuthService(_users, new FakeUnitOfWork(), _hasher, new FakeAccessTokenIssuer(), new SequentialTokenGenerator(), new AuthOptions()),
            _commands, new FakeCurrentUser(caller.Id, caller.Role), _clock, new FakeEnvironment(development))
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };

    private UsersController Users(DefaultHttpContext http) =>
        new(_commands, new UserQueries(new EmptyReadStore()), new FakeCurrentUser(_admin.Id, Role.Admin), _clock)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };

    private static ApiProblem ProblemOf(IActionResult result, int status)
    {
        var problem = Assert.IsType<ProblemObjectResult>(result);
        Assert.Equal(status, problem.StatusCode);
        return Assert.IsAssignableFrom<ApiProblem>(problem.Value);
    }

    [Fact]
    public async Task ChangeMyPasswordAnswers204AndClearsTheRefreshCookie()
    {
        var http = Http();

        var result = await Me(http, _member).ChangeMyPassword(
            new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "a-brand-new-password" });

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(1, http.Response.Headers.SetCookie.Count);
        var cookie = http.Response.Headers.SetCookie.ToString();
        Assert.StartsWith(RefreshCookie.Name + "=;", cookie, StringComparison.Ordinal);
        Assert.Contains("max-age=0", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=" + RefreshCookie.CookiePath, cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChangeMyPasswordCookieIsNotSecureInDevelopmentLikeTheOtherAuthCookies()
    {
        var http = Http();

        await Me(http, _member, development: true).ChangeMyPassword(
            new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "a-brand-new-password" });

        Assert.DoesNotContain("secure", http.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChangeMyPasswordWithAWrongCurrentPasswordIs400OnCurrentPasswordAndKeepsTheCookie()
    {
        var http = Http();

        var result = await Me(http, _member).ChangeMyPassword(
            new ChangePasswordRequest { CurrentPassword = "wrong-password-x", NewPassword = "a-brand-new-password" });

        var problem = Assert.IsType<ValidationApiProblem>(ProblemOf(result, 400));
        Assert.Equal("Identity.CurrentPasswordIncorrect", problem.Code);
        Assert.Contains("currentPassword", problem.Errors.Keys);
        Assert.Equal(0, http.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public async Task ChangeMyPasswordWithATooShortNewPasswordIs400OnNewPassword()
    {
        var http = Http();

        var result = await Me(http, _member).ChangeMyPassword(
            new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "short" });

        var problem = Assert.IsType<ValidationApiProblem>(ProblemOf(result, 400));
        Assert.Equal("Identity.PasswordPolicy", problem.Code);
        Assert.Contains("newPassword", problem.Errors.Keys);
        Assert.Equal(0, http.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public async Task CreateUserAnswers201WithLocationAndTheUserDto()
    {
        var result = await Users(Http()).CreateUser(
            new CreateUserRequest { Email = "New@Example.com", DisplayName = "New", Password = Password, Role = Role.Member });

        var created = Assert.IsType<CreatedResult>(result);
        var dto = Assert.IsType<UserDto>(created.Value);
        Assert.Equal($"/api/v1/admin/users/{dto.Id}", created.Location);
        Assert.Equal("new@example.com", dto.Email);
        Assert.Equal(IdentityTestData.Now, dto.CreatedAt);
    }

    [Fact]
    public async Task CreateUserWithATakenEmailIs409()
    {
        var result = await Users(Http()).CreateUser(
            new CreateUserRequest { Email = "MEMBER@example.com", DisplayName = "Dup", Password = Password, Role = Role.Member });

        Assert.Equal("Identity.EmailTaken", ProblemOf(result, 409).Code);
    }

    [Theory]
    [InlineData("bad", "Name", Password, "Identity.EmailInvalid", "email")]
    [InlineData("a@example.com", "", Password, "Identity.DisplayNameInvalid", "displayName")]
    [InlineData("a@example.com", "Name", "short", "Identity.PasswordPolicy", "password")]
    public async Task CreateUserValidationFailuresNameTheirField(string email, string name, string password, string code, string field)
    {
        var result = await Users(Http()).CreateUser(
            new CreateUserRequest { Email = email, DisplayName = name, Password = password, Role = Role.Member });

        var problem = Assert.IsType<ValidationApiProblem>(ProblemOf(result, 400));
        Assert.Equal(code, problem.Code);
        Assert.Contains(field, problem.Errors.Keys);
    }

    [Fact]
    public async Task UnknownUserIs404WithTheUserNotFoundCode()
    {
        var result = await Users(Http()).ChangeUserRole(Guid.NewGuid(), new ChangeRoleRequest { Role = Role.Admin });

        Assert.Equal("Identity.UserNotFound", ProblemOf(result, 404).Code);
    }

    [Fact]
    public async Task DemotingTheLastAdminIs409()
    {
        var result = await Users(Http()).ChangeUserRole(_admin.Id.Value, new ChangeRoleRequest { Role = Role.Member });

        Assert.Equal("Identity.LastAdmin", ProblemOf(result, 409).Code);
    }

    [Fact]
    public async Task DeactivateAndReactivateAnswerTheUpdatedUser()
    {
        var off = await Users(Http()).DeactivateUser(_member.Id.Value);
        var on = await Users(Http()).ReactivateUser(_member.Id.Value);

        Assert.False(Assert.IsType<UserDto>(Assert.IsType<OkObjectResult>(off).Value).IsActive);
        Assert.True(Assert.IsType<UserDto>(Assert.IsType<OkObjectResult>(on).Value).IsActive);
    }

    [Fact]
    public async Task DeactivatingAnInactiveUserIs409()
    {
        await Users(Http()).DeactivateUser(_member.Id.Value);

        var result = await Users(Http()).DeactivateUser(_member.Id.Value);

        Assert.Equal("Identity.UserAlreadyInactive", ProblemOf(result, 409).Code);
    }

    [Fact]
    public async Task ListUsersWithAMalformedCursorIs400OnCursor()
    {
        var result = await Users(Http()).ListUsers(cursor: "!!");

        var problem = Assert.IsType<ValidationApiProblem>(ProblemOf(result, 400));
        Assert.Contains("cursor", problem.Errors.Keys);
    }

    [Fact]
    public async Task GetUserOfAnUnknownIdIs404()
    {
        var result = await Users(Http()).GetUser(Guid.NewGuid());

        Assert.Equal("Identity.UserNotFound", ProblemOf(result, 404).Code);
    }

    [Fact]
    public async Task ListUsersMapsTheItemsAndTheCursor()
    {
        var store = new EmptyReadStore();
        store.Rows.Add(new UserReadModel(Guid.NewGuid(), "a@example.com", "A", Role.Member, true, IdentityTestData.Now));
        store.Rows.Add(new UserReadModel(Guid.NewGuid(), "b@example.com", "B", Role.Admin, false, IdentityTestData.Now));
        var controller = new UsersController(_commands, new UserQueries(store), new FakeCurrentUser(_admin.Id, Role.Admin), _clock)
        {
            ControllerContext = new ControllerContext { HttpContext = Http() },
        };

        var result = await controller.ListUsers(limit: 1);

        var page = Assert.IsType<UserPage>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal("a@example.com", Assert.Single(page.Items).Email);
        Assert.NotNull(page.NextCursor);
    }

    private sealed class EmptyReadStore : IUserReadStore
    {
        public List<UserReadModel> Rows { get; } = [];

        public Task<IReadOnlyList<UserReadModel>> ListAsync(
            Role? role, bool? isActive, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserReadModel>>(Rows.Skip(skip).Take(take).ToList());

        public Task<UserReadModel?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.Id == userId));

        public Dictionary<Guid, List<UserTeamReadModel>> Teams { get; } = [];

        public Task<IReadOnlyList<UserTeamReadModel>> ListTeamsAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserTeamReadModel>>(Teams.TryGetValue(userId, out var teams) ? teams : []);
    }

    private sealed class FakeEnvironment(bool development) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "TaskPilot.Api.Tests";

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; } = string.Empty;

        public string EnvironmentName { get; set; } = development ? "Development" : "Production";

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
