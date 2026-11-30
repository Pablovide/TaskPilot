namespace TaskPilot.Domain.Projects.Repositories;

public abstract record CredentialInput
{
    private CredentialInput() { }
    public sealed record KeepInput : CredentialInput;
    public sealed record ClearInput : CredentialInput;
    public sealed record ReplaceInput(string Value) : CredentialInput;
    public static CredentialInput Keep { get; } = new KeepInput();
    public static CredentialInput Clear { get; } = new ClearInput();
}
