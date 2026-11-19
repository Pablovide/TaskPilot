using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Contracts.Admin;

/// <summary>The request field a user validation error belongs to, so a 400 carries <c>errors[field]</c> (conventions 2.1).</summary>
internal static class UserErrorFields
{
    public static string? For(DomainError error) => error.Code switch
    {
        "Identity.EmailInvalid" => "email",
        "Identity.DisplayNameInvalid" => "displayName",
        "Identity.PasswordPolicy" => "password",
        "Identity.CurrentPasswordIncorrect" => "currentPassword",
        "Validation.Failed" => "role",
        _ => null,
    };
}
