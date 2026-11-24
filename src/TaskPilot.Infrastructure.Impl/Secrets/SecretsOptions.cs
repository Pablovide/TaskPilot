namespace TaskPilot.Infrastructure.Secrets;

/// <summary>
/// Bound from the "Secrets" section (<c>Secrets__EncryptionKey</c>, <c>Secrets__KeyId</c>, optional <c>Secrets__RetiredKeys__&lt;keyId&gt;</c>).
/// The key is never logged and never part of an exception message (ADR 0099).
/// </summary>
public sealed class SecretsOptions
{
    public const string SectionName = "Secrets";

    public const string DefaultKeyId = "k1";

    public const int KeySizeBytes = 32;

    /// <summary>Base64 of exactly 32 bytes. Required outside Development.</summary>
    public string? EncryptionKey { get; set; }

    /// <summary>Id written into every new value; a later rotation keeps the old key under its id in <see cref="RetiredKeys"/>.</summary>
    public string KeyId { get; set; } = DefaultKeyId;

    /// <summary>Old keys (id to base64 key) that can still decrypt values written before a rotation.</summary>
    public Dictionary<string, string> RetiredKeys { get; set; } = [];
}
