using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Projects;

public sealed class Project : AggregateRoot<ProjectId>
{
    public const int DescriptionMaxLength = 4000;

    private readonly List<ProjectAccess> _accesses = [];

    private Project()
    {
        Name = null!;
        Key = null!;
        Description = string.Empty;
    }

    private Project(ProjectName name, ProjectKey key, string description, DateTimeOffset createdAt)
        : base(ProjectId.New())
    {
        Name = name;
        Key = key;
        Description = description;
        CreatedAt = createdAt;
        NextTaskNumber = 1;
    }

    public ProjectName Name { get; private set; }

    // DECISION: the key is immutable (no rename method) so stored task keys like "TP-42" never drift.
    public ProjectKey Key { get; private set; }

    public string Description { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool Archived { get; private set; }

    public int NextTaskNumber { get; private set; }

    public IReadOnlyList<ProjectAccess> Accesses => _accesses.AsReadOnly();

    public RepositoryLink? RepositoryLink { get; private set; }

    // DECISION: creation is not Admin-only (spec silent), so the factory takes no role.
    public static Result<Project> Create(
        ProjectName name, ProjectKey key, string? description, bool keyTaken, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(key);

        if (keyTaken)
        {
            return Result.Failure<Project>(ProjectErrors.KeyTaken);
        }

        var text = description?.Trim() ?? string.Empty;
        if (text.Length > DescriptionMaxLength)
        {
            return Result.Failure<Project>(ProjectErrors.DescriptionTooLong);
        }

        var project = new Project(name, key, text, now);
        project.Raise(new ProjectCreated(project.Id, now));
        return project;
    }

    // DECISION: archive/unarchive take no role (doc signature); the application decides who may archive.
    public Result Archive()
    {
        if (Archived)
        {
            return Result.Failure(ProjectErrors.Archived);
        }

        Archived = true;
        return Result.Success();
    }

    public Result Unarchive()
    {
        if (!Archived)
        {
            return Result.Failure(ProjectErrors.NotArchived);
        }

        Archived = false;
        return Result.Success();
    }

    // DECISION: access grants may still change on an archived project.
    public Result GrantAccess(TeamId teamId, UserId actor, Role actorRole, DateTimeOffset now)
    {
        if (actorRole != Role.Admin)
        {
            return Result.Failure(ProjectErrors.NotAdmin);
        }

        if (_accesses.Exists(a => a.Id == teamId))
        {
            return Result.Failure(ProjectErrors.AccessAlreadyGranted);
        }

        _accesses.Add(ProjectAccess.Create(teamId, actor, now));
        Raise(new ProjectAccessGranted(Id, teamId, actor, now));
        return Result.Success();
    }

    // DECISION: adds `now` to the doc signature; the domain never reads the clock and the event needs OccurredAt.
    public Result RevokeAccess(TeamId teamId, Role actorRole, DateTimeOffset now)
    {
        if (actorRole != Role.Admin)
        {
            return Result.Failure(ProjectErrors.NotAdmin);
        }

        var access = _accesses.Find(a => a.Id == teamId);
        if (access is null)
        {
            return Result.Failure(ProjectErrors.AccessNotFound);
        }

        _accesses.Remove(access);
        Raise(new ProjectAccessRevoked(Id, teamId, now));
        return Result.Success();
    }

    public bool HasAccess(IReadOnlyCollection<TeamId> userTeams)
    {
        ArgumentNullException.ThrowIfNull(userTeams);
        return userTeams.Any(team => _accesses.Exists(a => a.Id == team));
    }

    public Result LinkRepository(
        RepositoryUrl url,
        BranchName defaultBranch,
        EncryptedSecret? credential,
        Role actorRole,
        IReadOnlyCollection<TeamId> actorTeams)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(defaultBranch);

        if (!CanConfigureRepository(actorRole, actorTeams))
        {
            return Result.Failure(ProjectErrors.NoAccess);
        }

        if (RepositoryLink is not null)
        {
            return Result.Failure(ProjectErrors.RepositoryAlreadyLinked);
        }

        RepositoryLink = RepositoryLink.Create(url, defaultBranch, credential);
        return Result.Success();
    }

    public Result UpdateRepositoryLink(
        RepositoryUrl url,
        BranchName defaultBranch,
        EncryptedSecret? credential,
        Role actorRole,
        IReadOnlyCollection<TeamId> actorTeams)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(defaultBranch);

        if (!CanConfigureRepository(actorRole, actorTeams))
        {
            return Result.Failure(ProjectErrors.NoAccess);
        }

        if (RepositoryLink is null)
        {
            return Result.Failure(ProjectErrors.RepositoryNotLinked);
        }

        RepositoryLink.Update(url, defaultBranch, credential);
        return Result.Success();
    }

    public Result UnlinkRepository(Role actorRole, IReadOnlyCollection<TeamId> actorTeams)
    {
        if (!CanConfigureRepository(actorRole, actorTeams))
        {
            return Result.Failure(ProjectErrors.NoAccess);
        }

        if (RepositoryLink is null)
        {
            return Result.Failure(ProjectErrors.RepositoryNotLinked);
        }

        RepositoryLink = null;
        return Result.Success();
    }

    // Called by the worker; no actor.
    public Result RecordSync(DateTimeOffset now)
    {
        if (RepositoryLink is null)
        {
            return Result.Failure(ProjectErrors.RepositoryNotLinked);
        }

        RepositoryLink.RecordSync(now);
        return Result.Success();
    }

    // DECISION: tasks cannot be created in an archived project (no explicit spec rule).
    public Result<TaskNumber> ReserveTaskNumber()
    {
        if (Archived)
        {
            return Result.Failure<TaskNumber>(ProjectErrors.Archived);
        }

        var number = TaskNumber.Create(NextTaskNumber);
        if (number.IsFailure)
        {
            return number;
        }

        NextTaskNumber++;
        return number;
    }

    private bool CanConfigureRepository(Role actorRole, IReadOnlyCollection<TeamId> actorTeams)
    {
        ArgumentNullException.ThrowIfNull(actorTeams);
        return actorRole == Role.Admin || HasAccess(actorTeams);
    }
}
