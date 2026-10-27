using System.Security.Cryptography;
using System.Text;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Infrastructure.Identity;

internal sealed class Sha256RefreshTokenGenerator : IRefreshTokenGenerator
{
    private const int TokenBytes = 32;

    public string Generate() => Base64Url(RandomNumberGenerator.GetBytes(TokenBytes));

    // SHA-256 is enough for a 256-bit random secret (no need for a slow KDF) and keeps the lookup deterministic.
    public string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
