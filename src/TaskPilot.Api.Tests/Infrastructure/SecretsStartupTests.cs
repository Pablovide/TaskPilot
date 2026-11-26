using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Infrastructure.Secrets;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class SecretsStartupTests
{
    private static string NewBase64Key() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    private static ServiceProvider Build(IConfiguration configuration, ILoggerProvider? logger = null)
    {
        var services = new ServiceCollection().AddLogging(b =>
        {
            if (logger is not null)
            {
                b.AddProvider(logger);
            }
        });
        services.AddSecretProtection(configuration);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData(null)]
    public void MissingKeyOutsideDevelopmentFailsFastNamingTheSetting(string? environment)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(Config(("environment", environment))));

        Assert.Contains("Secrets:EncryptionKey", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("environment")]
    [InlineData("ASPNETCORE_ENVIRONMENT")]
    [InlineData("DOTNET_ENVIRONMENT")]
    public void DevelopmentWithoutKeyGeneratesAnEphemeralOneAndWarns(string key)
    {
        var logs = new CapturingLoggerProvider();

        using var provider = Build(Config((key, "Development")), logs);
        var protector = provider.GetRequiredService<ISecretProtector>();

        Assert.Equal("x", protector.Unprotect(protector.Protect("x").Value).Value);
        var warning = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("Secrets:EncryptionKey", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EphemeralKeysDifferBetweenStarts()
    {
        using var a = Build(Config(("environment", "Development")));
        using var b = Build(Config(("environment", "Development")));
        var stored = a.GetRequiredService<ISecretProtector>().Protect("x").Value;

        Assert.True(b.GetRequiredService<ISecretProtector>().Unprotect(stored).IsFailure);
    }

    [Fact]
    public void ConfiguredKeyWorksOutsideDevelopmentAndSurvivesARestart()
    {
        var key = NewBase64Key();
        var config = Config(("Secrets:EncryptionKey", key), ("Secrets:KeyId", "prod-1"));
        using var first = Build(config);
        using var second = Build(config);

        var stored = first.GetRequiredService<ISecretProtector>().Protect("sk-1").Value;

        Assert.StartsWith("v1:prod-1:", stored.Ciphertext, StringComparison.Ordinal);
        Assert.Equal("sk-1", second.GetRequiredService<ISecretProtector>().Unprotect(stored).Value);
    }

    [Fact]
    public void DefaultKeyIdIsUsedWhenNoneIsConfigured()
    {
        using var provider = Build(Config(("Secrets:EncryptionKey", NewBase64Key())));

        var stored = provider.GetRequiredService<ISecretProtector>().Protect("x").Value;

        Assert.StartsWith("v1:k1:", stored.Ciphertext, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not-base64-!!!")]
    [InlineData("AAAA")]
    public void InvalidKeyFailsFastWithoutEchoingIt(string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(Config(("Secrets:EncryptionKey", key), ("environment", "Development"))));

        Assert.Contains("Secrets:EncryptionKey", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(key, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData(null)]
    public void ThePublicPlaceholderKeyFailsFastOutsideDevelopmentWithoutEchoingIt(string? environment)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(Config(
            ("environment", environment), ("Secrets:EncryptionKey", SecretsServiceCollectionExtensions.PublicPlaceholderKey))));

        Assert.Contains("Secrets__EncryptionKey", ex.Message, StringComparison.Ordinal);
        Assert.Contains("generate", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretsServiceCollectionExtensions.PublicPlaceholderKey, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePublicPlaceholderKeyWorksInDevelopment()
    {
        using var provider = Build(Config(
            ("environment", "Development"), ("Secrets:EncryptionKey", SecretsServiceCollectionExtensions.PublicPlaceholderKey)));

        var protector = provider.GetRequiredService<ISecretProtector>();

        Assert.Equal("x", protector.Unprotect(protector.Protect("x").Value).Value);
    }

    // So a changed example value cannot silently escape the refusal.
    [Fact]
    public void TheRefusedPlaceholderIsTheOneInTheEnvExample()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".env.example")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        Assert.Contains(
            "Secrets__EncryptionKey=" + SecretsServiceCollectionExtensions.PublicPlaceholderKey,
            File.ReadAllLines(Path.Combine(directory.FullName, ".env.example")));
    }

    [Fact]
    public void InvalidKeyIdFailsFast()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Build(Config(("Secrets:EncryptionKey", NewBase64Key()), ("Secrets:KeyId", "a:b"))));

        Assert.Contains("Secrets:KeyId", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RetiredKeysDecryptOldValues()
    {
        var oldKey = NewBase64Key();
        using var old = Build(Config(("Secrets:EncryptionKey", oldKey), ("Secrets:KeyId", "k1")));
        var stored = old.GetRequiredService<ISecretProtector>().Protect("sk-old").Value;

        using var rotated = Build(Config(
            ("Secrets:EncryptionKey", NewBase64Key()), ("Secrets:KeyId", "k2"), ("Secrets:RetiredKeys:k1", oldKey)));

        Assert.Equal("sk-old", rotated.GetRequiredService<ISecretProtector>().Unprotect(stored).Value);
    }

    [Fact]
    public void RetiredKeyReusingTheActiveIdOrWithABadValueFailsFast()
    {
        var key = NewBase64Key();

        var reuse = Assert.Throws<InvalidOperationException>(
            () => Build(Config(("Secrets:EncryptionKey", key), ("Secrets:KeyId", "k1"), ("Secrets:RetiredKeys:k1", key))));
        var bad = Assert.Throws<InvalidOperationException>(
            () => Build(Config(("Secrets:EncryptionKey", key), ("Secrets:RetiredKeys:old", "AAAA"))));

        Assert.Contains("Secrets:RetiredKeys", reuse.Message, StringComparison.Ordinal);
        Assert.Contains("Secrets:RetiredKeys:old", bad.Message, StringComparison.Ordinal);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Capture(Entries);

        public void Dispose()
        {
        }

        private sealed class Capture(List<(LogLevel, string)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
