using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Domain.Projects.Commands;

/// <summary>
/// Project administration (U6, U7): create, archive, unarchive, grant and revoke team access. The Api policy makes them
/// Administrator-only; the domain repeats the role check where it has one (Grant/Revoke). Every operation on an existing project
/// loads it through <see cref="ProjectAccessGuard"/> (missing and inaccessible are the same 404). <c>now</c> is a parameter (B12).
/// DECISION: a failed save (concurrent writer, unique-index race on the key) answers <see cref="ConcurrencyErrors.Conflict"/>; projects
/// declare no ETag (ADR 0039).
/// </summary>
public sealed class ProjectCommands(
    ProjectAccessGuard guard,
    IProjectRepository projects,
    IProjectReadStore readStore,
    IOptimisticUnitOfWork unitOfWork)
{
    public async Task<Result<ProjectReadModel>> CreateAsync(
        string? name, string? key, string? description, UserId actor, Role actorRole, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var projectName = ProjectName.Create(name);
        if (projectName.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(projectName.Error);
        }

        var projectKey = ProjectKey.Create(key);
        if (projectKey.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(projectKey.Error);
        }

        var keyTaken = await projects.ExistsByKeyAsync(projectKey.Value, cancellationToken);
        var project = Project.Create(projectName.Value, projectKey.Value, description, keyTaken, now);
        if (project.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(project.Error);
        }

        await projects.AddAsync(project.Value, cancellationToken);
        return await SaveAndReadAsync(project.Value.Id, actor, actorRole, cancellationToken);
    }

    public Task<Result<ProjectReadModel>> ArchiveAsync(
        ProjectId projectId, UserId actor, Role actorRole, CancellationToken cancellationToken = default) =>
        ChangeAsync(projectId, actor, actorRole, p => p.Archive(), cancellationToken);

    public Task<Result<ProjectReadModel>> UnarchiveAsync(
        ProjectId projectId, UserId actor, Role actorRole, CancellationToken cancellationToken = default) =>
        ChangeAsync(projectId, actor, actorRole, p => p.Unarchive(), cancellationToken);

    public async Task<Result<ProjectAccessReadModel>> GrantAccessAsync(
        ProjectId projectId, TeamId teamId, UserId actor, Role actorRole, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var loaded = await guard.GetProjectAsync(projectId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<ProjectAccessReadModel>(loaded.Error);
        }

        if (!await readStore.TeamExistsAsync(teamId.Value, cancellationToken))
        {
            return Result.Failure<ProjectAccessReadModel>(AuthErrors.TeamNotFound);
        }

        var project = loaded.Value;
        var granted = project.GrantAccess(teamId, actor, actorRole, now);
        if (granted.IsFailure)
        {
            return Result.Failure<ProjectAccessReadModel>(granted.Error);
        }

        await projects.UpdateAsync(project, cancellationToken);
        var saved = await SaveAsync(cancellationToken);
        if (saved.IsFailure)
        {
            return Result.Failure<ProjectAccessReadModel>(saved.Error);
        }

        var access = project.Accesses.First(a => a.Id == teamId);
        return Result.Success(new ProjectAccessReadModel(access.Id.Value, access.GrantedBy.Value, access.GrantedAt));
    }

    public async Task<Result> RevokeAccessAsync(
        ProjectId projectId, TeamId teamId, Role actorRole, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var loaded = await guard.GetProjectAsync(projectId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error);
        }

        var revoked = loaded.Value.RevokeAccess(teamId, actorRole, now);
        if (revoked.IsFailure)
        {
            return revoked;
        }

        await projects.UpdateAsync(loaded.Value, cancellationToken);
        return await SaveAsync(cancellationToken);
    }

    private async Task<Result<ProjectReadModel>> ChangeAsync(
        ProjectId projectId, UserId actor, Role actorRole, Func<Project, Result> change, CancellationToken cancellationToken)
    {
        var loaded = await guard.GetProjectAsync(projectId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(loaded.Error);
        }

        // DECISION: the domain's Archive/Unarchive take no role (see Project), so the application enforces Administrator here
        // as well as the Api policy; otherwise a member with access could archive if the attribute were ever lost.
        if (actorRole != Role.Admin)
        {
            return Result.Failure<ProjectReadModel>(ProjectErrors.NotAdmin);
        }

        var changed = change(loaded.Value);
        if (changed.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(changed.Error);
        }

        await projects.UpdateAsync(loaded.Value, cancellationToken);
        return await SaveAndReadAsync(projectId, actor, actorRole, cancellationToken);
    }

    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
        if (saved.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return Result.Failure(ConcurrencyErrors.Conflict);
        }

        return Result.Success();
    }

    private async Task<Result<ProjectReadModel>> SaveAndReadAsync(
        ProjectId projectId, UserId actor, Role actorRole, CancellationToken cancellationToken)
    {
        var saved = await SaveAsync(cancellationToken);
        if (saved.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(saved.Error);
        }

        var read = await readStore.GetAsync(projectId.Value, actor.Value, actorRole, cancellationToken);
        return read is null ? Result.Failure<ProjectReadModel>(ProjectErrors.NotFound) : Result.Success(read);
    }
}
