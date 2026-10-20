using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

public interface ISecretProtector
{
    Result<EncryptedSecret> Protect(string plaintext);
    Result<string> Unprotect(EncryptedSecret secret);
}
