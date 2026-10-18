using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

public sealed record EncryptedSecret
{
    private EncryptedSecret(string ciphertext)
    {
        Ciphertext = ciphertext;
    }

    public string Ciphertext { get; }

    public static Result<EncryptedSecret> Create(string? ciphertext) =>
        string.IsNullOrWhiteSpace(ciphertext)
            ? Result.Failure<EncryptedSecret>(CommonErrors.EncryptedSecretEmpty)
            : Result.Success(new EncryptedSecret(ciphertext));

    public override string ToString() => "EncryptedSecret { Ciphertext = ***** }";
}
