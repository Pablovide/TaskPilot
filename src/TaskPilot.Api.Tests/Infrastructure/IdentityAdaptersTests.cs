using TaskPilot.Infrastructure.Identity;

namespace TaskPilot.Api.Tests.Infrastructure;

public class IdentityAdaptersTests
{
    [Fact]
    public void PasswordHasherRoundTripsAndRejectsAWrongPassword()
    {
        var hasher = new IdentityPasswordHasher();

        var hash = hasher.Hash("correct-horse-battery");

        Assert.NotEqual("correct-horse-battery", hash);
        Assert.True(hasher.Verify(hash, "correct-horse-battery"));
        Assert.False(hasher.Verify(hash, "Correct-horse-battery"));
    }

    [Fact]
    public void PasswordHasherSaltsEveryHash()
    {
        var hasher = new IdentityPasswordHasher();

        Assert.NotEqual(hasher.Hash("same"), hasher.Hash("same"));
    }

    [Fact]
    public void RefreshTokensAre256BitUniqueAndUrlSafe()
    {
        var generator = new Sha256RefreshTokenGenerator();

        var tokens = Enumerable.Range(0, 50).Select(_ => generator.Generate()).ToList();

        Assert.Equal(50, tokens.Distinct().Count());
        Assert.All(tokens, t =>
        {
            Assert.Equal(43, t.Length);
            Assert.DoesNotContain('+', t);
            Assert.DoesNotContain('/', t);
            Assert.DoesNotContain('=', t);
        });
    }

    [Fact]
    public void TokenHashIsDeterministicHexAndDiffersFromTheToken()
    {
        var generator = new Sha256RefreshTokenGenerator();
        var token = generator.Generate();

        var hash = generator.Hash(token);

        Assert.Equal(hash, generator.Hash(token));
        Assert.Equal(64, hash.Length);
        Assert.NotEqual(token, hash);
        Assert.NotEqual(hash, generator.Hash(generator.Generate()));
    }
}
