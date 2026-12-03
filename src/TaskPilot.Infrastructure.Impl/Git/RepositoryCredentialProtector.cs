using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Infrastructure.Git;

public sealed class RepositoryCredentialProtector(ISecretProtector inner) : IRepositoryCredentialProtector
{
    public Result<EncryptedSecret> Protect(string plaintext) => inner.Protect(plaintext);
}
