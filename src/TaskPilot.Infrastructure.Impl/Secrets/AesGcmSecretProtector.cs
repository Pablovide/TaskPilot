using System.Security.Cryptography;
using System.Text;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Secrets;

/// <summary>
/// AES-256-GCM <see cref="ISecretProtector"/> (task 3.5a O7, ADR 0099). Stored format inside <see cref="EncryptedSecret"/>:
/// <c>v1:&lt;keyId&gt;:&lt;base64 nonce(12)&gt;:&lt;base64 ciphertext+tag(16)&gt;</c>. A fresh random 96-bit nonce per call; the version and key id
/// are bound to the ciphertext as associated data so a value cannot be relabelled with another key id. No method ever puts the
/// plaintext, a key or the stored value into an exception message or a result description.
/// </summary>
public sealed class AesGcmSecretProtector : ISecretProtector
{
    public const string Version = "v1";

    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly string _activeKeyId;
    private readonly Dictionary<string, byte[]> _keys;

    public AesGcmSecretProtector(string activeKeyId, byte[] activeKey, IReadOnlyDictionary<string, byte[]>? retiredKeys = null)
    {
        ValidateKeyId(activeKeyId);
        ValidateKey(activeKey);
        _activeKeyId = activeKeyId;
        _keys = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [activeKeyId] = (byte[])activeKey.Clone() };
        foreach (var (id, key) in retiredKeys ?? new Dictionary<string, byte[]>())
        {
            ValidateKeyId(id);
            ValidateKey(key);
            _keys.TryAdd(id, (byte[])key.Clone());
        }
    }

    public static bool IsValidKeyId(string? keyId) =>
        !string.IsNullOrWhiteSpace(keyId) && keyId.Length <= 64 && keyId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    public Result<EncryptedSecret> Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return Result.Failure<EncryptedSecret>(SecretProtectionErrors.ProtectFailed);
        }

        try
        {
            var plain = Encoding.UTF8.GetBytes(plaintext);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var cipher = new byte[plain.Length];
            var tag = new byte[TagSize];
            using (var aes = new AesGcm(_keys[_activeKeyId], TagSize))
            {
                aes.Encrypt(nonce, plain, cipher, tag, Associated(_activeKeyId));
            }

            var combined = new byte[cipher.Length + TagSize];
            cipher.CopyTo(combined, 0);
            tag.CopyTo(combined, cipher.Length);
            var stored = $"{Version}:{_activeKeyId}:{Convert.ToBase64String(nonce)}:{Convert.ToBase64String(combined)}";
            return EncryptedSecret.Create(stored);
        }
        catch (CryptographicException)
        {
            return Result.Failure<EncryptedSecret>(SecretProtectionErrors.ProtectFailed);
        }
    }

    public Result<string> Unprotect(EncryptedSecret secret)
    {
        if (secret is null)
        {
            return Result.Failure<string>(SecretProtectionErrors.Malformed);
        }

        var parts = secret.Ciphertext.Split(':');
        if (parts.Length != 4 || parts[0] != Version || !IsValidKeyId(parts[1]))
        {
            return Result.Failure<string>(SecretProtectionErrors.Malformed);
        }

        if (!TryFromBase64(parts[2], out var nonce) || nonce.Length != NonceSize
            || !TryFromBase64(parts[3], out var combined) || combined.Length <= TagSize)
        {
            return Result.Failure<string>(SecretProtectionErrors.Malformed);
        }

        if (!_keys.TryGetValue(parts[1], out var key))
        {
            return Result.Failure<string>(SecretProtectionErrors.UnknownKey);
        }

        try
        {
            var cipherLength = combined.Length - TagSize;
            var plain = new byte[cipherLength];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, combined.AsSpan(0, cipherLength), combined.AsSpan(cipherLength), plain, Associated(parts[1]));
            return Result.Success(Encoding.UTF8.GetString(plain));
        }
        catch (CryptographicException)
        {
            return Result.Failure<string>(SecretProtectionErrors.Tampered);
        }
    }

    public override string ToString() => "AesGcmSecretProtector { Keys = ***** }";

    private static byte[] Associated(string keyId) => Encoding.UTF8.GetBytes($"{Version}:{keyId}");

    private static bool TryFromBase64(string text, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromBase64String(text);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }

    private static void ValidateKeyId(string keyId)
    {
        if (!IsValidKeyId(keyId))
        {
            throw new ArgumentException("A key id is 1 to 64 letters, digits, '-', '_' or '.'.", nameof(keyId));
        }
    }

    private static void ValidateKey(byte[] key)
    {
        if (key is null || key.Length != SecretsOptions.KeySizeBytes)
        {
            throw new ArgumentException($"An encryption key must be exactly {SecretsOptions.KeySizeBytes} bytes.", nameof(key));
        }
    }
}
