using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Projects;

/// <summary>What an update of a repository link does with the stored credential (3.5b G3): keep, replace or clear it.</summary>
public sealed record RepositoryCredentialUpdate
{
    private readonly bool _keepsStored;
    private readonly EncryptedSecret? _replacement;

    private RepositoryCredentialUpdate(bool keepsStored, EncryptedSecret? replacement)
    {
        _keepsStored = keepsStored;
        _replacement = replacement;
    }

    public static RepositoryCredentialUpdate Keep { get; } = new(true, null);

    public static RepositoryCredentialUpdate Clear { get; } = new(false, null);

    public static RepositoryCredentialUpdate Replace(EncryptedSecret credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        return new(false, credential);
    }

    internal EncryptedSecret? ApplyTo(EncryptedSecret? stored) => _keepsStored ? stored : _replacement;
}
