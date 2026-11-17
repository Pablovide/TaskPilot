using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Users;

/// <summary>Errors only the user commands produce.</summary>
public static class UserCommandErrors
{
    // DECISION: an undefined role is the contract's generic validation failure; the Api binds the enum, so this is a backstop.
    public static readonly DomainError RoleInvalid = DomainError.Validation("Validation.Failed", "The role is not valid.");

    // DECISION: a malformed cursor is the contract's generic 400 (conventions: "a malformed cursor is 400"); the Tasks.* code would name the wrong module.
    public static readonly DomainError CursorInvalid = DomainError.Validation("Validation.Failed", "The cursor is not valid.");
}
