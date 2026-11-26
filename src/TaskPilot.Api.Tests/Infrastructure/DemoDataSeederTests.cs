using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Infrastructure.Seeding;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure;

public class DemoDataSeederTests
{
    private readonly InMemoryUserRepository _users = new();
    private readonly InMemoryTeamRepository _teams = new();
    private readonly InMemoryProjectRepository _projects = new();
    private readonly InMemoryTaskRepository _tasks = new();
    private readonly InMemoryRoundRepository _rounds = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeClock _clock = new(IdentityTestData.Now);

    private BootstrapAdminService Bootstrap() => new(_users, _unitOfWork, _hasher);

    private readonly TaskPilot.Api.Tests.Http.AiProviderHarness.InMemoryConfigRepository _aiProviders = new();

    private DemoDataSeeder Seeder() => new(_users, _teams, _projects, _tasks, _rounds, _aiProviders, _unitOfWork, _hasher, _clock);

    [Fact]
    public async Task AiProviderSeedCreatesAnOllamaConfigOnceAndNeverOverwrites()
    {
        await Bootstrap().EnsureAdminAsync("admin@example.com", "pw", _clock.Now);

        var created = await Seeder().SeedOllamaProviderAsync("admin@example.com", "qwen2.5:0.5b", new Uri("http://ollama:11434"));
        var again = await Seeder().SeedOllamaProviderAsync("admin@example.com", "other:1b", new Uri("http://elsewhere:11434"));

        Assert.True(created);
        Assert.False(again);
        var stored = Assert.IsType<TaskPilot.Domain.Agents.Providers.AiProviderConfig>(_aiProviders.Stored);
        Assert.Equal(TaskPilot.Domain.Agents.Providers.ProviderKind.Ollama, stored.Kind);
        Assert.Equal("qwen2.5:0.5b", stored.Model);
        Assert.Equal(new Uri("http://ollama:11434"), stored.Endpoint);
        Assert.Null(stored.ApiKey);
    }

    [Fact]
    public async Task AiProviderSeedNeedsTheAdministrator()
    {
        Assert.False(await Seeder().SeedOllamaProviderAsync("nobody@example.com", "qwen2.5:0.5b", new Uri("http://ollama:11434")));
        Assert.Null(_aiProviders.Stored);
    }

    [Fact]
    public async Task SeedWithoutTheAdminDoesNothing()
    {
        var outcome = await Seeder().SeedAsync("admin@example.com", "pw");

        Assert.Equal(DemoSeedOutcome.AdminMissing, outcome);
        Assert.Empty(_teams.Items);
    }

    [Fact]
    public async Task SeedBuildsTheDemoSetThroughTheDomainFactories()
    {
        await Bootstrap().EnsureAdminAsync("admin@example.com", "pw", _clock.Now);

        var outcome = await Seeder().SeedAsync("admin@example.com", "pw");

        Assert.Equal(DemoSeedOutcome.Seeded, outcome);
        var team = Assert.Single(_teams.Items);
        Assert.Equal(3, team.Members.Count);
        Assert.Equal(3, _projects.Items.Count);
        Assert.All(_projects.Items, p => Assert.Contains(p.Accesses, a => a.Id == team.Id));
        Assert.InRange(_tasks.Items.Count, 12, 14);
        foreach (var status in Enum.GetValues<TaskStatus>())
        {
            Assert.Contains(_tasks.Items, t => t.Status == status);
        }

        Assert.Contains(_tasks.Items, t => t.Assignee is { IsAgent: true });
        Assert.Contains(_tasks.Items, t => t.Blocked is not null);
        Assert.All(_tasks.Items.Where(t => t.Status != TaskStatus.Backlog), t => Assert.NotNull(t.Score));
        Assert.All(_tasks.Items.Where(t => t.Status is TaskStatus.Doing or TaskStatus.Review or TaskStatus.Done), t => Assert.NotNull(t.Assignee));
        Assert.Equal(_tasks.Items.Count(t => t.Status != TaskStatus.Backlog), _rounds.Items.Count);
    }

    [Fact]
    public async Task SeedIsIdempotent()
    {
        await Bootstrap().EnsureAdminAsync("admin@example.com", "pw", _clock.Now);
        await Seeder().SeedAsync("admin@example.com", "pw");
        var users = _users.Items.Count;
        var tasks = _tasks.Items.Count;
        var projects = _projects.Items.Count;

        var again = await Seeder().SeedAsync("admin@example.com", "pw");

        Assert.Equal(DemoSeedOutcome.AlreadySeeded, again);
        Assert.Equal(users, _users.Items.Count);
        Assert.Equal(tasks, _tasks.Items.Count);
        Assert.Equal(projects, _projects.Items.Count);
        Assert.Single(_teams.Items);
    }

    [Fact]
    public async Task SeedNumbersTasksPerProjectFromOne()
    {
        await Bootstrap().EnsureAdminAsync("admin@example.com", "pw", _clock.Now);
        await Seeder().SeedAsync("admin@example.com", "pw");

        foreach (var project in _projects.Items)
        {
            var numbers = _tasks.Items.Where(t => t.ProjectId == project.Id).Select(t => t.Number.Value).Order().ToList();
            Assert.Equal(Enumerable.Range(1, numbers.Count), numbers);
        }
    }
}
