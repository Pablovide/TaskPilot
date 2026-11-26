using System.Security.Cryptography;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Infrastructure.Secrets;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class AesGcmSecretProtectorTests
{
    private const string Secret = "sk-ant-THIS-IS-A-SECRET-1234567890";

    private static byte[] NewKey() => RandomNumberGenerator.GetBytes(32);

    private static AesGcmSecretProtector Protector(string keyId = "k1", byte[]? key = null) => new(keyId, key ?? NewKey());

    private static string Stored(AesGcmSecretProtector protector, string text = Secret) => protector.Protect(text).Value.Ciphertext;

    // The API allows 2000 printable ASCII characters and a key id has at most 64: the column (nvarchar(4000)) always holds the result.
    [Fact]
    public void TheLongestAllowedApiKeyWithTheLongestKeyIdFitsTheColumn()
    {
        var stored = Stored(Protector(new string('k', 64)), new string('~', 2000));

        Assert.InRange(stored.Length, 1, 4000);
    }

    private static EncryptedSecret Wrap(string stored) => EncryptedSecret.Create(stored).Value;

    [Fact]
    public void RoundTrips()
    {
        var protector = Protector();

        var back = protector.Unprotect(protector.Protect(Secret).Value);

        Assert.True(back.IsSuccess);
        Assert.Equal(Secret, back.Value);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("très-secrèt-üñî-\U0001F511")]
    public void RoundTripsUnicodeAndShortValues(string text)
    {
        var protector = Protector();

        Assert.Equal(text, protector.Unprotect(protector.Protect(text).Value).Value);
    }

    [Fact]
    public void FormatIsVersionedKeyIdNonceAndCiphertextWithTag()
    {
        var stored = Stored(Protector("key-2026"));

        var parts = stored.Split(':');
        Assert.Equal(4, parts.Length);
        Assert.Equal("v1", parts[0]);
        Assert.Equal("key-2026", parts[1]);
        Assert.Equal(12, Convert.FromBase64String(parts[2]).Length);
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(Secret) + 16, Convert.FromBase64String(parts[3]).Length);
    }

    [Fact]
    public void SamePlaintextGivesDistinctNoncesAndCiphertexts()
    {
        var protector = Protector();

        var values = Enumerable.Range(0, 50).Select(_ => Stored(protector)).ToList();

        Assert.Equal(50, values.Select(v => v.Split(':')[2]).Distinct().Count());
        Assert.Equal(50, values.Distinct().Count());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void TamperedNonceOrCiphertextIsDetected(int part)
    {
        var protector = Protector();
        var parts = Stored(protector).Split(':');
        var bytes = Convert.FromBase64String(parts[part]);
        bytes[0] ^= 0x01;
        parts[part] = Convert.ToBase64String(bytes);

        var result = protector.Unprotect(Wrap(string.Join(':', parts)));

        Assert.True(result.IsFailure);
        Assert.Equal(SecretProtectionErrors.Tampered, result.Error);
    }

    [Fact]
    public void TamperedTagIsDetected()
    {
        var protector = Protector();
        var parts = Stored(protector).Split(':');
        var bytes = Convert.FromBase64String(parts[3]);
        bytes[^1] ^= 0x80;
        parts[3] = Convert.ToBase64String(bytes);

        Assert.Equal(SecretProtectionErrors.Tampered, protector.Unprotect(Wrap(string.Join(':', parts))).Error);
    }

    [Fact]
    public void RelabellingTheKeyIdIsDetectedEvenWhenBothKeysExist()
    {
        var key = NewKey();
        var protector = new AesGcmSecretProtector("k1", key, new Dictionary<string, byte[]> { ["k2"] = key });
        var parts = Stored(protector).Split(':');
        parts[1] = "k2";

        Assert.Equal(SecretProtectionErrors.Tampered, protector.Unprotect(Wrap(string.Join(':', parts))).Error);
    }

    [Fact]
    public void UnknownKeyIdIsAFailure()
    {
        var stored = Stored(Protector("old"));

        var result = Protector("new").Unprotect(Wrap(stored));

        Assert.Equal(SecretProtectionErrors.UnknownKey, result.Error);
    }

    [Fact]
    public void WrongKeyUnderTheSameIdIsAFailure()
    {
        var stored = Stored(Protector("k1"));

        var result = Protector("k1").Unprotect(Wrap(stored));

        Assert.Equal(SecretProtectionErrors.Tampered, result.Error);
    }

    [Fact]
    public void RetiredKeyStillDecryptsAfterRotation()
    {
        var oldKey = NewKey();
        var stored = Stored(new AesGcmSecretProtector("k1", oldKey));
        var rotated = new AesGcmSecretProtector("k2", NewKey(), new Dictionary<string, byte[]> { ["k1"] = oldKey });

        Assert.Equal(Secret, rotated.Unprotect(Wrap(stored)).Value);
        Assert.StartsWith("v1:k2:", Stored(rotated), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("plain-text")]
    [InlineData("v1:k1:abc")]
    [InlineData("v2:k1:AAAAAAAAAAAAAAAA:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("v1::AAAAAAAAAAAAAAAA:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("v1:k 1:AAAAAAAAAAAAAAAA:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("v1:k1:not base64!:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("v1:k1:AAAAAAAAAAAAAAAA:not base64!")]
    [InlineData("v1:k1:AAAA:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("v1:k1:AAAAAAAAAAAAAAAA:AAAA")]
    [InlineData("v1:k1:AAAAAAAAAAAAAAAA:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==:extra")]
    public void MalformedValuesAreFailuresNotExceptions(string stored)
    {
        var result = Protector().Unprotect(Wrap(stored));

        Assert.True(result.IsFailure);
        Assert.Equal(SecretProtectionErrors.Malformed, result.Error);
    }

    [Theory]
    [InlineData("")]
    public void EmptyPlaintextIsRefused(string text)
    {
        Assert.Equal(SecretProtectionErrors.ProtectFailed, Protector().Protect(text).Error);
    }

    [Fact]
    public void NothingSecretAppearsInToStringOrResultsOrErrors()
    {
        var key = NewKey();
        var protector = new AesGcmSecretProtector("k1", key);
        var stored = protector.Protect(Secret).Value;
        var failures = new[]
        {
            protector.Unprotect(Wrap("garbage")).Error.Description,
            protector.Unprotect(Wrap(stored.Ciphertext.Replace("v1:k1", "v1:other", StringComparison.Ordinal))).Error.Description,
            Protector("k1").Unprotect(stored).Error.Description,
        };

        var everything = string.Join('|', stored.ToString(), protector.ToString(), string.Join('|', failures));
        Assert.DoesNotContain(Secret, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(key), everything, StringComparison.Ordinal);
        Assert.DoesNotContain(stored.Ciphertext, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, stored.Ciphertext, StringComparison.Ordinal);
    }

    [Fact]
    public void ConstructorRejectsABadKeyOrKeyIdWithoutEchoingTheKey()
    {
        var shortKey = new byte[16];

        var ex = Assert.Throws<ArgumentException>(() => new AesGcmSecretProtector("k1", shortKey));
        Assert.DoesNotContain(Convert.ToBase64String(shortKey), ex.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => new AesGcmSecretProtector("bad:id", NewKey()));
        Assert.Throws<ArgumentException>(() => new AesGcmSecretProtector("", NewKey()));
    }

    [Fact]
    public void ProtectorKeepsACopyOfTheKey()
    {
        var key = NewKey();
        var protector = new AesGcmSecretProtector("k1", key);
        var stored = protector.Protect(Secret).Value;

        Array.Clear(key);

        Assert.Equal(Secret, protector.Unprotect(stored).Value);
    }
}
