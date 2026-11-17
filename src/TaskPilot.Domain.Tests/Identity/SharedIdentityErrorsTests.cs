using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Domain.Tests.Identity;

/// <summary>B3: the errors pre-added for the users and teams workstreams, pinned to the codes of docs/api/conventions.md section 2.3.</summary>
public class SharedIdentityErrorsTests
{
    public static TheoryData<DomainError, string, ErrorType> Errors => new()
    {
        { IdentityErrors.UserNotFound, "Identity.UserNotFound", ErrorType.NotFound },
        { IdentityErrors.PasswordPolicy, "Identity.PasswordPolicy", ErrorType.Validation },
        { IdentityErrors.CurrentPasswordIncorrect, "Identity.CurrentPasswordIncorrect", ErrorType.Validation },
        { AuthErrors.TeamNotFound, "Common.NotFound", ErrorType.NotFound },
        { AuthErrors.PasswordPolicy, "Identity.PasswordPolicy", ErrorType.Validation },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public void ErrorHasTheContractCodeAndKind(DomainError error, string code, ErrorType type)
    {
        Assert.Equal(code, error.Code);
        Assert.Equal(type, error.Type);
        Assert.False(string.IsNullOrWhiteSpace(error.Description));
    }

    [Fact]
    public void BootstrapAndIdentityShareOnePasswordPolicyError() =>
        Assert.Same(IdentityErrors.PasswordPolicy, AuthErrors.PasswordPolicy);
}
