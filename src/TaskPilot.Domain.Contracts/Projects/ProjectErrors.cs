using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects;

public static class ProjectErrors
{
    public static readonly DomainError NotFound = DomainError.NotFound(
        "Projects.NotFound", "The project does not exist or is not accessible.");
    public static readonly DomainError NameInvalid = DomainError.Validation(
        "Projects.NameInvalid", "Project name is required and must be at most 100 characters.");

    public static readonly DomainError KeyInvalid = DomainError.Validation(
        "Projects.KeyInvalid", "Project key must be 2 to 10 uppercase letters (A-Z).");

    public static readonly DomainError KeyTaken = DomainError.Conflict(
        "Projects.KeyTaken", "A project with this key already exists.");

    public static readonly DomainError DescriptionTooLong = DomainError.Validation(
        "Projects.DescriptionTooLong", "Project description must be at most 4000 characters.");

    public static readonly DomainError RepositoryUrlInvalid = DomainError.Validation(
        "Projects.RepositoryUrlInvalid", "Repository URL must be an absolute https URL without user information, query or fragment.");

    public static readonly DomainError RepositoryUrlSchemeNotAllowed = DomainError.Validation(
        "Projects.RepositoryUrlSchemeNotAllowed", "Repository URL must use https.");

    public static readonly DomainError RepositoryHostNotAllowed = DomainError.Validation(
        "Projects.RepositoryHostNotAllowed", "The repository host is not allowed on this installation.");

    public static readonly DomainError RepositoryNotSynced = DomainError.Conflict(
        "Projects.RepositoryNotSynced", "The repository has not been synced successfully yet.");

    public static readonly DomainError BranchNotFound = DomainError.NotFound(
        "Projects.BranchNotFound", "The repository has no branch with this name.");

    public static readonly DomainError CommitShaInvalid = DomainError.Validation(
        "Projects.CommitShaInvalid", "A commit id must be 40 hexadecimal characters.");

    public static readonly DomainError NotAdmin = DomainError.Forbidden(
        "Projects.NotAdmin", "Only an administrator can perform this action.");

    public static readonly DomainError NoAccess = DomainError.Forbidden(
        "Projects.NoAccess", "The user has no access to this project.");

    public static readonly DomainError AccessAlreadyGranted = DomainError.Conflict(
        "Projects.AccessAlreadyGranted", "The team already has access to this project.");

    public static readonly DomainError AccessNotFound = DomainError.NotFound(
        "Projects.AccessNotFound", "The team has no access grant on this project.");

    public static readonly DomainError RepositoryNotLinked = DomainError.NotFound(
        "Projects.RepositoryNotLinked", "The project has no linked repository.");

    public static readonly DomainError RepositoryAlreadyLinked = DomainError.Conflict(
        "Projects.RepositoryAlreadyLinked", "The project already has a linked repository.");

    public static readonly DomainError AgentPushNeedsCredential = DomainError.Validation(
        "Projects.AgentPushNeedsCredential", "Agents can only push to a repository with a stored token.");

    public static readonly DomainError Archived = DomainError.Conflict(
        "Projects.Archived", "The project is archived.");

    public static readonly DomainError NotArchived = DomainError.Conflict(
        "Projects.NotArchived", "The project is not archived.");

    public static readonly DomainError CursorInvalid = DomainError.Validation(
        "Projects.CursorInvalid", "The cursor is not valid.");
}
