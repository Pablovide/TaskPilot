using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Infrastructure.Secrets;

public static class SecretsServiceCollectionExtensions
{
    /// <summary>The placeholder committed in <c>.env.example</c>. It is public, so it is only accepted as the active key in Development.</summary>
    public const string PublicPlaceholderKey = "lGlTK3BNNt0cOqZX2CYGlD6B7Go/VbIo6fe5x4nBl5Y=";

    /// <summary>
    /// Registers <see cref="AesGcmSecretProtector"/>. The key is validated here, at startup: outside Development a missing or invalid
    /// <c>Secrets:EncryptionKey</c> throws with a message that names the setting, never its value (task 3.5a C12, ADR 0099).
    /// </summary>
    public static IServiceCollection AddSecretProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(SecretsOptions.SectionName).Get<SecretsOptions>() ?? new SecretsOptions();
        var protector = Build(options, IsDevelopment(configuration), out var ephemeral);
        services.AddSingleton<ISecretProtector>(provider =>
        {
            if (ephemeral)
            {
                EphemeralKeyWarning(
                    provider.GetService<ILoggerFactory>()?.CreateLogger("TaskPilot.Infrastructure.Secrets") ?? NullLogger.Instance, null);
            }

            return protector;
        });
        return services;
    }

    private static readonly Action<ILogger, Exception?> EphemeralKeyWarning = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(1, nameof(EphemeralKeyWarning)),
        "Secrets:EncryptionKey is not set; using an ephemeral key (Development only). Stored secrets will not survive a restart.");

    // DECISION: Infrastructure has no Hosting.Abstractions, so Development is read from the configuration keys the host itself uses.
    // Absent means Production (the .NET default), i.e. the key is required.
    internal static bool IsDevelopment(IConfiguration configuration)
    {
        var name = configuration["environment"] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"];
        return string.Equals(name, "Development", StringComparison.OrdinalIgnoreCase);
    }

    internal static AesGcmSecretProtector Build(SecretsOptions options, bool isDevelopment, out bool ephemeral)
    {
        ephemeral = false;
        var keyId = string.IsNullOrWhiteSpace(options.KeyId) ? SecretsOptions.DefaultKeyId : options.KeyId;
        if (!AesGcmSecretProtector.IsValidKeyId(keyId))
        {
            throw new InvalidOperationException("Secrets:KeyId must be 1 to 64 letters, digits, '-', '_' or '.'.");
        }

        byte[] key;
        if (string.IsNullOrWhiteSpace(options.EncryptionKey))
        {
            if (!isDevelopment)
            {
                throw new InvalidOperationException(
                    "Secrets:EncryptionKey is required outside Development: set it to a base64 string of 32 random bytes (Secrets__EncryptionKey).");
            }

            ephemeral = true;
            key = RandomNumberGenerator.GetBytes(SecretsOptions.KeySizeBytes);
        }
        else
        {
            key = ParseKey(options.EncryptionKey, "Secrets:EncryptionKey");

            // Compared as bytes, so another base64 spelling of the same key is refused too.
            if (!isDevelopment && key.AsSpan().SequenceEqual(Convert.FromBase64String(PublicPlaceholderKey)))
            {
                throw new InvalidOperationException(
                    "Secrets:EncryptionKey is the public placeholder of .env.example, which is only allowed in Development: "
                    + "generate your own key (openssl rand -base64 32) and set it in Secrets__EncryptionKey.");
            }
        }

        var retired = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (id, value) in options.RetiredKeys)
        {
            if (!AesGcmSecretProtector.IsValidKeyId(id))
            {
                throw new InvalidOperationException("A key id under Secrets:RetiredKeys must be 1 to 64 letters, digits, '-', '_' or '.'.");
            }

            if (id == keyId)
            {
                throw new InvalidOperationException("Secrets:RetiredKeys must not reuse the id of the active key (Secrets:KeyId).");
            }

            retired[id] = ParseKey(value, $"Secrets:RetiredKeys:{id}");
        }

        return new AesGcmSecretProtector(keyId, key, retired);
    }

    private static byte[] ParseKey(string? base64, string setting)
    {
        try
        {
            var bytes = Convert.FromBase64String(base64 ?? string.Empty);
            if (bytes.Length == SecretsOptions.KeySizeBytes)
            {
                return bytes;
            }
        }
        catch (FormatException)
        {
            // falls through to the single, value-free message below
        }

        throw new InvalidOperationException($"{setting} must be a base64 string that decodes to exactly {SecretsOptions.KeySizeBytes} bytes.");
    }
}
