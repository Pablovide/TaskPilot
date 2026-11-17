using System.Text;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Tests.Projects.Projects;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using Proj = TaskPilot.Domain.Projects.Projects.Project;

namespace TaskPilot.Domain.Tests.Projects.Queries;

public class ProjectDetailQueriesTests
{
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeProjectReadStore _store = new();
    private readonly UserId _user = UserId.New();
    private readonly Proj _project = ProjectBuilder.NewProject();

    public ProjectDetailQueriesTests()
    {
        _projects.Items.Add(_project);
        _store.Projects.Add(new ProjectReadModel(_project.Id.Value, "TaskPilot", "TP", "d", ProjectBuilder.Now, false, false, Role.Member, 0, 0, 0, null));
    }

    private ProjectDetailQueries Sut => new(new ProjectAccessGuard(_projects, new FakeTaskItemRepository(), _access), _store);

    [Fact]
    public async Task GetReturnsTheProject()
    {
        var result = await Sut.GetAsync(_project.Id, _user, Role.Member);

        Assert.True(result.IsSuccess);
        Assert.Equal("TP", result.Value.Key);
    }

    [Fact]
    public async Task GetOfAMissingProjectIsNotFound() =>
        Assert.Equal(ProjectErrors.NotFound, (await Sut.GetAsync(ProjectId.New(), _user, Role.Member)).Error);

    [Fact]
    public async Task GetWithoutAccessIsNotFoundAndNeverReadsTheStore()
    {
        _access.DeniedProjects.Add(_project.Id);

        var result = await Sut.GetAsync(_project.Id, _user, Role.Member);

        Assert.Equal(ProjectErrors.NotFound, result.Error);
        Assert.Empty(_store.Calls);
    }

    [Fact]
    public async Task GetIsNotFoundWhenTheStoreHidesTheProject()
    {
        _store.Projects.Clear();

        Assert.Equal(ProjectErrors.NotFound, (await Sut.GetAsync(_project.Id, _user, Role.Member)).Error);
    }

    [Fact]
    public async Task GetStillReadsAnArchivedProject()
    {
        _project.Archive();

        Assert.True((await Sut.GetAsync(_project.Id, _user, Role.Member)).IsSuccess);
    }

    [Fact]
    public async Task ListAccessReturnsTheGrants()
    {
        var grant = new ProjectAccessReadModel(Guid.NewGuid(), Guid.NewGuid(), ProjectBuilder.Now);
        _store.Access.Add(grant);

        var result = await Sut.ListAccessAsync(_project.Id);

        Assert.Equal([grant], result.Value);
    }

    [Fact]
    public async Task ListAccessOfAMissingProjectIsNotFound() =>
        Assert.Equal(ProjectErrors.NotFound, (await Sut.ListAccessAsync(ProjectId.New())).Error);

    [Fact]
    public async Task ListAccessWithoutAccessIsNotFound()
    {
        _access.DeniedProjects.Add(_project.Id);

        Assert.Equal(ProjectErrors.NotFound, (await Sut.ListAccessAsync(_project.Id)).Error);
        Assert.Empty(_store.Calls);
    }

    private void AddMembers(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _store.Members.Add(new ProjectMemberReadModel(Guid.NewGuid(), $"User {i}", i % 2 == 0));
        }
    }

    [Fact]
    public async Task ListMembersReturnsOnePageWithoutACursorWhenAllFit()
    {
        AddMembers(3);

        var result = await Sut.ListMembersAsync(_project.Id, 50, null);

        Assert.Equal(3, result.Value.Items.Count);
        Assert.Null(result.Value.NextCursor);
    }

    [Fact]
    public async Task ListMembersPagesWithAnOpaqueCursor()
    {
        AddMembers(5);

        var first = (await Sut.ListMembersAsync(_project.Id, 2, null)).Value;
        var second = (await Sut.ListMembersAsync(_project.Id, 2, first.NextCursor)).Value;
        var third = (await Sut.ListMembersAsync(_project.Id, 2, second.NextCursor)).Value;

        Assert.Equal(2, first.Items.Count);
        Assert.NotNull(first.NextCursor);
        Assert.Equal(_store.Members.Skip(2).Take(2), second.Items);
        Assert.Equal(_store.Members.Skip(4), third.Items);
        Assert.Null(third.NextCursor);
    }

    [Fact]
    public async Task ListMembersWithExactlyLimitRowsHasNoNextPage()
    {
        AddMembers(2);

        Assert.Null((await Sut.ListMembersAsync(_project.Id, 2, null)).Value.NextCursor);
    }

    [Theory]
    [InlineData("not-base64!")]
    [InlineData("eDoy")]
    public async Task ListMembersRejectsAMalformedCursor(string cursor) =>
        Assert.Equal(ProjectErrors.CursorInvalid, (await Sut.ListMembersAsync(_project.Id, 10, cursor)).Error);

    [Fact]
    public async Task ListMembersRejectsANegativeOffsetCursor()
    {
        var cursor = Convert.ToBase64String(Encoding.UTF8.GetBytes("o:-1"));

        Assert.Equal(ProjectErrors.CursorInvalid, (await Sut.ListMembersAsync(_project.Id, 10, cursor)).Error);
    }

    [Fact]
    public async Task ListMembersOfAMissingProjectIsNotFound() =>
        Assert.Equal(ProjectErrors.NotFound, (await Sut.ListMembersAsync(ProjectId.New(), 10, null)).Error);

    [Fact]
    public async Task ListMembersWithoutAccessIsNotFoundEvenWithABadCursor()
    {
        _access.DeniedProjects.Add(_project.Id);

        Assert.Equal(ProjectErrors.NotFound, (await Sut.ListMembersAsync(_project.Id, 10, "!!")).Error);
    }
}
