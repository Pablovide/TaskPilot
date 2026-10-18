using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common;

public static class CommonErrors
{
    public static readonly DomainError ScoreInvalid = DomainError.Validation(
        "Common.ScoreInvalid", "Score must be one of 1, 2, 3, 5, 8 or 13.");

    public static readonly DomainError ActorHumanRequiresUser = DomainError.Validation(
        "Common.ActorHumanRequiresUser", "A human actor requires a user id.");

    public static readonly DomainError ActorAgentForbidsUser = DomainError.Validation(
        "Common.ActorAgentForbidsUser", "An agent actor cannot have a user id.");

    public static readonly DomainError TaskNumberInvalid = DomainError.Validation(
        "Common.TaskNumberInvalid", "Task number must be greater than zero.");

    public static readonly DomainError BranchNameInvalid = DomainError.Validation(
        "Common.BranchNameInvalid", "Branch name is not a valid git branch name.");

    public static readonly DomainError TokenUsageNegative = DomainError.Validation(
        "Common.TokenUsageNegative", "Token counts cannot be negative.");

    public static readonly DomainError TokenUsageOverflow = DomainError.Validation(
        "Common.TokenUsageOverflow", "Token counts are too large.");

    public static readonly DomainError EncryptedSecretEmpty = DomainError.Validation(
        "Common.EncryptedSecretEmpty", "Encrypted secret cannot be empty.");

    public static readonly DomainError ReadyRefinementInvalid = DomainError.Validation(
        "Common.ReadyRefinementInvalid", "A ready refinement needs round, task and a valid confirmed score.");
}
