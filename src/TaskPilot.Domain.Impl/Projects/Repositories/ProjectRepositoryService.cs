using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>Project-scoped application operations for the read-only repository link.</summary>
public sealed class ProjectRepositoryService(
    ProjectAccessGuard guard, IProjectRepository projects, IOptimisticUnitOfWork unitOfWork,
    IRepositoryUrlPolicy urlPolicy, IRepositoryCredentialProtector protector, IRepositorySyncDispatcher dispatcher)
{
    public async Task<Result<ProjectRepositorySnapshot>> GetAsync(ProjectId id, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(loaded.Error);
        return loaded.Value.RepositoryLink is { } link
            ? Result.Success(ToSnapshot(link))
            : Result.Failure<ProjectRepositorySnapshot>(ProjectErrors.RepositoryNotLinked);
    }

    public async Task<Result<IReadOnlyList<ProjectRepositoryBranchSnapshot>>> ListBranchesAsync(ProjectId id, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure<IReadOnlyList<ProjectRepositoryBranchSnapshot>>(loaded.Error);
        var link = loaded.Value.RepositoryLink;
        if (link is null) return Result.Failure<IReadOnlyList<ProjectRepositoryBranchSnapshot>>(ProjectErrors.RepositoryNotLinked);
        if (!link.HasSuccessfulSync) return Result.Failure<IReadOnlyList<ProjectRepositoryBranchSnapshot>>(ProjectErrors.RepositoryNotSynced);
        var branches = link.Branches.OrderByDescending(b => b.Name.Value == link.DefaultBranch.Value)
            .ThenByDescending(b => b.LastCommitAt).Select(b => new ProjectRepositoryBranchSnapshot(
                b.Name.Value, b.HeadCommit.Value, b.LastCommitAt, b.Name == link.DefaultBranch)).ToList();
        return Result.Success<IReadOnlyList<ProjectRepositoryBranchSnapshot>>(branches);
    }

    public async Task<Result<ProjectRepositorySnapshot>> LinkAsync(ProjectId id, string? urlText, string? branchText,
        string? credentialText, Role role, IReadOnlyCollection<TeamId> teams, DateTimeOffset now, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(loaded.Error);
        var url = RepositoryUrl.Create(urlText);
        if (url.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(url.Error);
        var allowed = urlPolicy.EnsureAllowed(url.Value);
        if (allowed.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(allowed.Error);
        var branch = BranchName.Create(branchText);
        if (branch.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(branch.Error);
        EncryptedSecret? credential = null;
        if (!string.IsNullOrWhiteSpace(credentialText))
        {
            var protectedValue = protector.Protect(credentialText);
            if (protectedValue.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(protectedValue.Error);
            credential = protectedValue.Value;
        }
        var project = loaded.Value;
        var linked = project.LinkRepository(url.Value, branch.Value, credential, role, project.Accesses.Select(a => a.Id).ToArray());
        if (linked.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(linked.Error);
        var link = project.RepositoryLink!;
        project.MarkSyncQueued(link.Id);
        await projects.UpdateAsync(project, ct);
        var saved = await SaveAsync(ct);
        if (saved.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(saved.Error);
        await PublishOrRecordFailureAsync(project, link.Id, now, ct);
        return Result.Success(ToSnapshot(link));
    }

    public async Task<Result<ProjectRepositorySnapshot>> UpdateAsync(ProjectId id, string? urlText, string? branchText,
        CredentialInput credentialInput, Role role, IReadOnlyCollection<TeamId> teams, DateTimeOffset now, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(loaded.Error);
        var url = RepositoryUrl.Create(urlText);
        if (url.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(url.Error);
        var allowed = urlPolicy.EnsureAllowed(url.Value);
        if (allowed.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(allowed.Error);
        var branch = BranchName.Create(branchText);
        if (branch.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(branch.Error);
        RepositoryCredentialUpdate update;
        if (credentialInput is CredentialInput.ReplaceInput replacement)
        {
            var protectedValue = protector.Protect(replacement.Value);
            if (protectedValue.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(protectedValue.Error);
            update = RepositoryCredentialUpdate.Replace(protectedValue.Value);
        }
        else update = credentialInput is CredentialInput.ClearInput
            ? RepositoryCredentialUpdate.Clear : RepositoryCredentialUpdate.Keep;
        var project = loaded.Value;
        var changed = project.UpdateRepositoryLink(url.Value, branch.Value, update, role, project.Accesses.Select(a => a.Id).ToArray());
        if (changed.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(changed.Error);
        var link = project.RepositoryLink!;
        if (changed.Value)
        {
            project.MarkSyncQueued(link.Id);
            await projects.UpdateAsync(project, ct);
            var saved = await SaveAsync(ct);
            if (saved.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(saved.Error);
            await PublishOrRecordFailureAsync(project, link.Id, now, ct);
        }
        return Result.Success(ToSnapshot(link));
    }

    public async Task<Result> UnlinkAsync(ProjectId id, Role role, IReadOnlyCollection<TeamId> teams, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure(loaded.Error);
        var link = loaded.Value.RepositoryLink;
        var result = loaded.Value.UnlinkRepository(role, loaded.Value.Accesses.Select(a => a.Id).ToArray());
        if (result.IsFailure) return result;
        await projects.UpdateAsync(loaded.Value, ct);
        var saved = await SaveAsync(ct);
        if (saved.IsFailure) return saved;
        // DECISION (3.5b WS6 O2): the unlink is committed; a broker failure must not turn it into an error. The orphaned clone
        // directory is removed by the sibling cleanup of the next successful sync of this project (C12) or by wiping the volume.
        try { await dispatcher.DispatchAsync(new DeleteRepositoryClone(id, link!.Id), ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { /* recorded above: unlink stands, clone cleaned later */ }
        return Result.Success();
    }

    public async Task<Result<ProjectRepositorySnapshot>> SyncAsync(ProjectId id, DateTimeOffset now, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(loaded.Error);
        var project = loaded.Value;
        if (project.Archived) return Result.Failure<ProjectRepositorySnapshot>(ProjectErrors.Archived);
        var link = project.RepositoryLink;
        if (link is null) return Result.Failure<ProjectRepositorySnapshot>(ProjectErrors.RepositoryNotLinked);
        if (link.SyncStatus is SyncStatus.Queued or SyncStatus.Syncing) return Result.Success(ToSnapshot(link));
        project.MarkSyncQueued(link.Id);
        await projects.UpdateAsync(project, ct);
        var saved = await SaveAsync(ct);
        if (saved.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(saved.Error);
        await PublishOrRecordFailureAsync(project, link.Id, now, ct);
        return Result.Success(ToSnapshot(link));
    }

    private async Task<Result> SaveAsync(CancellationToken ct)
    {
        var result = await unitOfWork.SaveCheckedAsync(ct);
        if (result.IsFailure) { unitOfWork.DiscardChanges(); return Result.Failure(ConcurrencyErrors.Conflict); }
        return Result.Success();
    }

    private async Task PublishOrRecordFailureAsync(Project project, RepositoryLinkId linkId, DateTimeOffset now, CancellationToken ct)
    {
        try { await dispatcher.DispatchAsync(new SyncRepository(project.Id, linkId, now), ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch
        {
            project.MarkSyncStarted(linkId);
            project.RecordSyncFailed(linkId, RepositorySyncFailure.NetworkError, now);
            await projects.UpdateAsync(project, ct);
            await SaveAsync(ct);
        }
    }

    private static ProjectRepositorySnapshot ToSnapshot(RepositoryLink link) => new(link.Id.Value, link.Url.Value,
        link.DefaultBranch.Value, link.Credential is not null, link.SyncStatus, link.LastSyncedAt, link.LastSyncError,
        link.HeadCommit?.Value, link.RepositorySizeBytes);
}
