using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>Protects a link credential before it reaches the project aggregate.</summary>
public interface IRepositoryCredentialProtector
{
    Result<EncryptedSecret> Protect(string plaintext);
}
