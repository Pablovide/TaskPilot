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

/// <summary>Project-scoped application operations for the repository link.</summary>
public sealed class ProjectRepositoryService(
    ProjectAccessGuard guard, IProjectRepository projects, IOptimisticUnitOfWork unitOfWork,
    IRepositoryUrlPolicy urlPolicy, IRepositoryCredentialProtector protector, IRepositorySyncDispatcher dispatcher,
    RepositorySyncTiming timing)
{
    public async Task<Result<ProjectRepositorySnapshot>> GetAsync(ProjectId id, DateTimeOffset now, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(loaded.Error);
        return loaded.Value.RepositoryLink is { } link
            ? Result.Success(ToSnapshot(link, now))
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
        string? credentialText, Role role, IReadOnlyCollection<TeamId> teams, DateTimeOffset now, bool allowAgentPush = false,
        CancellationToken ct = default)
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
        var linked = project.LinkRepository(url.Value, branch.Value, credential, role, project.Accesses.Select(a => a.Id).ToArray(),
            allowAgentPush);
        if (linked.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(linked.Error);
        var link = project.RepositoryLink!;
        project.MarkSyncQueued(link.Id, now);
        await projects.UpdateAsync(project, ct);
        var saved = await CommitAsync();
        if (saved.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(saved.Error);
        return Result.Success(await PublishOrRecordFailureAsync(project, link, now));
    }

    public async Task<Result<ProjectRepositorySnapshot>> UpdateAsync(ProjectId id, string? urlText, string? branchText,
        CredentialInput credentialInput, Role role, IReadOnlyCollection<TeamId> teams, DateTimeOffset now, bool? allowAgentPush = null,
        CancellationToken ct = default)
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
        var pushAllowedBefore = project.RepositoryLink?.AllowAgentPush;
        var changed = project.UpdateRepositoryLink(url.Value, branch.Value, update, role, project.Accesses.Select(a => a.Id).ToArray(),
            allowAgentPush);
        if (changed.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(changed.Error);
        var link = project.RepositoryLink!;
        if (!changed.Value && link.AllowAgentPush == pushAllowedBefore) return Result.Success(ToSnapshot(link, now));
        // DECISION (ADR 0164): the switch alone says nothing about the content of the repository: saved, no sync. Except when agents may
        // push from now on and no sync has read the default branch of the remote yet, which they must not push to (SA-2, ADR 0168).
        var needsSync = changed.Value || (link.AllowAgentPush && pushAllowedBefore != true && link.RemoteDefaultBranch is null);
        if (needsSync) project.MarkSyncQueued(link.Id, now);
        await projects.UpdateAsync(project, ct);
        var saved = await CommitAsync();
        if (saved.IsFailure) return Result.Failure<ProjectRepositorySnapshot>(saved.Error);
        return Result.Success(needsSync ? await PublishOrRecordFailureAsync(project, link, now) : ToSnapshot(link, now));
    }

    public async Task<Result> UnlinkAsync(ProjectId id, Role role, IReadOnlyCollection<TeamId> teams, CancellationToken ct = default)
    {
        var loaded = await guard.GetProjectAsync(id, ct);
        if (loaded.IsFailure) return Result.Failure(loaded.Error);
        var link = loaded.Value.RepositoryLink;
        var result = loaded.Value.UnlinkRepository(role, loaded.Value.Accesses.Select(a => a.Id).ToArray());
        if (result.IsFailure) return result;
        await projects.UpdateAsync(loaded.Value, ct);
        var saved = await CommitAsync();
        if (saved.IsFailure) return saved;
        // DECISION (3.5b WS6 O2): the unlink is committed; a broker failure must not turn it into an error. The orphaned clone
        // directory is removed by the sibling cleanup of the next successful sync of this project (C12) or by wiping the volume.
        try
        {
            using var limit = new CancellationTokenSource(timing.AfterRequestTimeout);
            await dispatcher.DispatchAsync(new DeleteRepositoryClone(id, link!.Id), limit.Token);
        }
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
        var pending = link.SyncStatus is SyncStatus.Queued or SyncStatus.Syncing;
        if (pending && !link.IsSyncStale(now, timing.StaleAfter)) return Result.Success(ToSnapshot(link, now));
        project.MarkSyncQueued(link.Id, now);
        await projects.UpdateAsync(project, ct);
        var saved = await CommitAsync();
        // DECISION (3.5b review 1 R1-05, ADR 0106): a lost save means another writer changed the link first (usually a parallel
        // Sync that queued it). Nothing is published; the answer is the state that writer left.
        if (saved.IsFailure) return await GetAsync(id, now, ct);
        return Result.Success(await PublishOrRecordFailureAsync(project, link, now));
    }

    private async Task<Result> SaveAsync(CancellationToken ct)
    {
        var result = await unitOfWork.SaveCheckedAsync(ct);
        if (result.IsFailure) { unitOfWork.DiscardChanges(); return Result.Failure(ConcurrencyErrors.Conflict); }
        return Result.Success();
    }

    // DECISION (3.5b review 1 R1-02, ADR 0106): a save that a message must follow does not end with the request either. A client
    // that disconnects while the database commits would otherwise leave the new state stored and its message never published.
    private async Task<Result> CommitAsync()
    {
        using var limit = new CancellationTokenSource(timing.AfterRequestTimeout);
        return await SaveAsync(limit.Token);
    }

    // Runs after the commit: never on the request token, each step bounded by its own timeout (review 1 R1-02).
    private async Task<ProjectRepositorySnapshot> PublishOrRecordFailureAsync(Project project, RepositoryLink link, DateTimeOffset now)
    {
        try
        {
            using var limit = new CancellationTokenSource(timing.AfterRequestTimeout);
            await dispatcher.DispatchAsync(new SyncRepository(project.Id, link.Id, now), limit.Token);
        }
        catch (Exception)
        {
            project.MarkSyncStarted(link.Id, now);
            project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, now);
            using var limit = new CancellationTokenSource(timing.AfterRequestTimeout);
            await projects.UpdateAsync(project, limit.Token);
            if ((await SaveAsync(limit.Token)).IsFailure)
            {
                // The link changed meanwhile (the message may have arrived after all): answer with what is stored.
                var current = await guard.GetProjectAsync(project.Id, limit.Token);
                if (current is { IsSuccess: true, Value.RepositoryLink: { } stored }) return ToSnapshot(stored, now);
            }
        }

        return ToSnapshot(link, now);
    }

    private ProjectRepositorySnapshot ToSnapshot(RepositoryLink link, DateTimeOffset now) => new(link.Id.Value, link.Url.Value,
        link.DefaultBranch.Value, link.Credential is not null, link.SyncStatus, link.LastSyncedAt, link.LastSyncError,
        link.HeadCommit?.Value, link.RepositorySizeBytes, link.IsSyncStale(now, timing.StaleAfter), link.AllowAgentPush);
}
