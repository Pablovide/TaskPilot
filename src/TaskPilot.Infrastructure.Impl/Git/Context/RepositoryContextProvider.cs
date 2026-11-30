using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>
/// <see cref="IRepositoryContextProvider"/> over the Worker's clone of the project's linked repository (3.5b G7, ADR 0109). It
/// only reads: the project is never changed or saved, and the clone is read through the object database.
/// </summary>
// DECISION (3.5b): the port names no actor, so no access check happens here; the caller (the agent pipeline) works on a task of
// the project. A project that does not exist or has no repository is answered like one that was never synced, the only
// "nothing to read" error of the port.
internal sealed class RepositoryContextProvider(
    IProjectRepository projects, IRepositoryCloneLocator clones, RepositoryContextBuilder builder)
    : IRepositoryContextProvider
{
    public async Task<Result<RepositoryContextResult>> GetContextAsync(
        RepositoryContextRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var project = await projects.GetByIdAsync(request.ProjectId, cancellationToken);
        if (project?.RepositoryLink is not { HasSuccessfulSync: true } link
            || !clones.TryGetClonePath(project.Id, link.Id, out var path))
        {
            return Result.Failure<RepositoryContextResult>(ProjectErrors.RepositoryNotSynced);
        }

        return builder.Build(path, new RepositoryContextSource(link.Url, link.DefaultBranch), request, cancellationToken);
    }
}
