using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Commands;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Tests.Projects.Projects;
using TaskPilot.Domain.Tests.Projects.Queries;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using Proj = TaskPilot.Domain.Projects.Projects.Project;

namespace TaskPilot.Domain.Tests.Projects.Commands;

public class ProjectCommandsTests
{
    private static readonly DateTimeOffset Now = ProjectBuilder.Now;
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeProjectReadStore _store = new();
    private readonly FakeOptimisticUnitOfWork _uow = new();
    private readonly UserId _admin = UserId.New();

    private ProjectCommands Sut => new(
        new ProjectAccessGuard(_projects, new FakeTaskItemRepository(), _access), _projects, _store, _uow);

    private Proj AddProject(string key = "TP")
    {
        var project = ProjectBuilder.NewProject(key);
        _projects.Items.Add(project);
        _store.Projects.Add(new ProjectReadModel(project.Id.Value, "TaskPilot", key, "d", Now, project.Archived, false, Role.Admin, 0, 0, 0, null));
        return project;
    }

    // The store fake answers by id; mirror what the real store does after the save by exposing the project the repository received.
    private Task<Result<ProjectReadModel>> CreateAsync(string? name, string? key, string? description)
    {
        _uow.BeforeSave = () =>
        {
            if (_projects.Added.Count > 0 && _store.Projects.TrueForAll(p => p.Id != _projects.Added[0].Id.Value))
            {
                var p = _projects.Added[0];
                _store.Projects.Add(new ProjectReadModel(p.Id.Value, p.Name.Value, p.Key.Value, p.Description, Now, false, false, Role.Admin, 0, 0, 0, null));
            }
        };
        return Sut.CreateAsync(name, key, description, _admin, Role.Admin, Now);
    }

    [Fact]
    public async Task CreateStoresAProjectWithNoAccess()
    {
        var result = await CreateAsync("TaskPilot", "TP", "desc");

        Assert.True(result.IsSuccess);
        var created = Assert.Single(_projects.Added);
        Assert.Empty(created.Accesses);
        Assert.Equal("TP", created.Key.Value);
        Assert.Equal(1, _uow.SuccessfulSaves);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task CreateRejectsAnEmptyName(string? name) =>
        Assert.Equal(ProjectErrors.NameInvalid, (await CreateAsync(name, "TP", null)).Error);

    [Fact]
    public async Task CreateRejectsANameOver100() =>
        Assert.Equal(ProjectErrors.NameInvalid, (await CreateAsync(new string('a', 101), "TP", null)).Error);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("tp")]
    [InlineData("ELEVENLETTER")]
    [InlineData("T1")]
    public async Task CreateRejectsAnInvalidKey(string? key)
    {
        var result = await CreateAsync("TaskPilot", key, null);

        Assert.Equal(ProjectErrors.KeyInvalid, result.Error);
        Assert.Empty(_projects.Added);
    }

    [Fact]
    public async Task CreateRejectsADuplicateKey()
    {
        AddProject("TP");

        var result = await CreateAsync("Other", "TP", null);

        Assert.Equal(ProjectErrors.KeyTaken, result.Error);
        Assert.Empty(_projects.Added);
    }

    [Fact]
    public async Task CreateRejectsADescriptionOver4000() =>
        Assert.Equal(ProjectErrors.DescriptionTooLong, (await CreateAsync("TaskPilot", "TP", new string('a', 4001))).Error);

    [Fact]
    public async Task CreateAnswersConflictWhenTheSaveRaces()
    {
        _uow.FailNextSaves = 1;

        var result = await Sut.CreateAsync("TaskPilot", "TP", null, _admin, Role.Admin, Now);

        Assert.Equal(ConcurrencyErrors.Conflict, result.Error);
        Assert.Equal(1, _uow.Discards);
    }

    [Fact]
    public async Task ArchiveMarksTheProjectArchived()
    {
        var project = AddProject();

        var result = await Sut.ArchiveAsync(project.Id, _admin, Role.Admin);

        Assert.True(result.IsSuccess);
        Assert.True(project.Archived);
    }

    [Fact]
    public async Task ArchiveTwiceIsAConflict()
    {
        var project = AddProject();
        project.Archive();

        Assert.Equal(ProjectErrors.Archived, (await Sut.ArchiveAsync(project.Id, _admin, Role.Admin)).Error);
    }

    [Fact]
    public async Task ArchiveOfAMissingProjectIsNotFound() =>
        Assert.Equal(ProjectErrors.NotFound, (await Sut.ArchiveAsync(ProjectId.New(), _admin, Role.Admin)).Error);

    [Fact]
    public async Task ArchiveByAMemberIsRefusedAndNothingChanges()
    {
        var project = AddProject();

        var result = await Sut.ArchiveAsync(project.Id, _admin, Role.Member);

        Assert.Equal(ProjectErrors.NotAdmin, result.Error);
        Assert.False(project.Archived);
    }

    [Fact]
    public async Task ArchiveByAMemberWithoutAccessIsNotFound()
    {
        var project = AddProject();
        _access.DeniedProjects.Add(project.Id);

        Assert.Equal(ProjectErrors.NotFound, (await Sut.ArchiveAsync(project.Id, _admin, Role.Member)).Error);
    }

    [Fact]
    public async Task UnarchiveRestoresTheProject()
    {
        var project = AddProject();
        project.Archive();

        var result = await Sut.UnarchiveAsync(project.Id, _admin, Role.Admin);

        Assert.True(result.IsSuccess);
        Assert.False(project.Archived);
    }

    [Fact]
    public async Task UnarchiveOfAnActiveProjectIsAConflict()
    {
        var project = AddProject();

        Assert.Equal(ProjectErrors.NotArchived, (await Sut.UnarchiveAsync(project.Id, _admin, Role.Admin)).Error);
    }

    [Fact]
    public async Task UnarchiveOfAMissingProjectIsNotFound() =>
        Assert.Equal(ProjectErrors.NotFound, (await Sut.UnarchiveAsync(ProjectId.New(), _admin, Role.Admin)).Error);

    [Fact]
    public async Task UnarchiveByAMemberIsRefused()
    {
        var project = AddProject();
        project.Archive();

        Assert.Equal(ProjectErrors.NotAdmin, (await Sut.UnarchiveAsync(project.Id, _admin, Role.Member)).Error);
        Assert.True(project.Archived);
    }

    [Fact]
    public async Task ArchiveAnswersConflictWhenTheSaveRaces()
    {
        var project = AddProject();
        _uow.FailNextSaves = 1;

        Assert.Equal(ConcurrencyErrors.Conflict, (await Sut.ArchiveAsync(project.Id, _admin, Role.Admin)).Error);
    }

    [Fact]
    public async Task GrantAddsTheTeam()
    {
        var project = AddProject();
        var team = TeamId.New();
        _store.Teams.Add(team.Value);

        var result = await Sut.GrantAccessAsync(project.Id, team, _admin, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(team.Value, result.Value.TeamId);
        Assert.Equal(_admin.Value, result.Value.GrantedBy);
        Assert.Equal(Now, result.Value.GrantedAt);
        Assert.Single(project.Accesses);
    }

    [Fact]
    public async Task GrantOnAnArchivedProjectIsAllowed()
    {
        var project = AddProject();
        project.Archive();
        var team = TeamId.New();
        _store.Teams.Add(team.Value);

        Assert.True((await Sut.GrantAccessAsync(project.Id, team, _admin, Role.Admin, Now)).IsSuccess);
    }

    [Fact]
    public async Task GrantOnAMissingProjectIsNotFound()
    {
        var team = TeamId.New();
        _store.Teams.Add(team.Value);

        Assert.Equal(ProjectErrors.NotFound, (await Sut.GrantAccessAsync(ProjectId.New(), team, _admin, Role.Admin, Now)).Error);
    }

    [Fact]
    public async Task GrantToAMissingTeamIsNotFound()
    {
        var project = AddProject();

        var result = await Sut.GrantAccessAsync(project.Id, TeamId.New(), _admin, Role.Admin, Now);

        Assert.Equal(AuthErrors.TeamNotFound, result.Error);
        Assert.Empty(project.Accesses);
    }

    [Fact]
    public async Task GrantTwiceIsAConflict()
    {
        var project = AddProject();
        var team = TeamId.New();
        _store.Teams.Add(team.Value);
        await Sut.GrantAccessAsync(project.Id, team, _admin, Role.Admin, Now);

        Assert.Equal(ProjectErrors.AccessAlreadyGranted, (await Sut.GrantAccessAsync(project.Id, team, _admin, Role.Admin, Now)).Error);
        Assert.Single(project.Accesses);
    }

    [Fact]
    public async Task GrantByAMemberIsRefused()
    {
        var project = AddProject();
        var team = TeamId.New();
        _store.Teams.Add(team.Value);

        Assert.Equal(ProjectErrors.NotAdmin, (await Sut.GrantAccessAsync(project.Id, team, _admin, Role.Member, Now)).Error);
        Assert.Empty(project.Accesses);
    }

    [Fact]
    public async Task GrantAnswersConflictWhenTheSaveRaces()
    {
        var project = AddProject();
        var team = TeamId.New();
        _store.Teams.Add(team.Value);
        _uow.FailNextSaves = 1;

        Assert.Equal(ConcurrencyErrors.Conflict, (await Sut.GrantAccessAsync(project.Id, team, _admin, Role.Admin, Now)).Error);
    }

    [Fact]
    public async Task RevokeRemovesTheGrant()
    {
        var project = AddProject();
        var team = TeamId.New();
        project.GrantAccess(team, _admin, Role.Admin, Now);

        var result = await Sut.RevokeAccessAsync(project.Id, team, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        Assert.Empty(project.Accesses);
    }

    [Fact]
    public async Task RevokeOfANonGrantedTeamIsNotFound()
    {
        var project = AddProject();

        Assert.Equal(ProjectErrors.AccessNotFound, (await Sut.RevokeAccessAsync(project.Id, TeamId.New(), Role.Admin, Now)).Error);
    }

    [Fact]
    public async Task RevokeOnAMissingProjectIsNotFound() =>
        Assert.Equal(ProjectErrors.NotFound, (await Sut.RevokeAccessAsync(ProjectId.New(), TeamId.New(), Role.Admin, Now)).Error);

    [Fact]
    public async Task RevokeByAMemberIsRefused()
    {
        var project = AddProject();
        var team = TeamId.New();
        project.GrantAccess(team, _admin, Role.Admin, Now);

        Assert.Equal(ProjectErrors.NotAdmin, (await Sut.RevokeAccessAsync(project.Id, team, Role.Member, Now)).Error);
        Assert.Single(project.Accesses);
    }

    [Fact]
    public async Task RevokeAnswersConflictWhenTheSaveRaces()
    {
        var project = AddProject();
        var team = TeamId.New();
        project.GrantAccess(team, _admin, Role.Admin, Now);
        _uow.FailNextSaves = 1;

        Assert.Equal(ConcurrencyErrors.Conflict, (await Sut.RevokeAccessAsync(project.Id, team, Role.Admin, Now)).Error);
    }
}
