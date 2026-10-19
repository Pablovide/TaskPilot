using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Common.ValueObjects;

public class EncryptedSecretTests
{
    [Fact]
    public void CreateWithCiphertextSucceeds()
    {
        var result = EncryptedSecret.Create("AbC123==");

        Assert.True(result.IsSuccess);
        Assert.Equal("AbC123==", result.Value.Ciphertext);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateEmptyCiphertextFails(string? ciphertext)
    {
        var result = EncryptedSecret.Create(ciphertext);

        Assert.True(result.IsFailure);
        Assert.Equal(CommonErrors.EncryptedSecretEmpty, result.Error);
    }

    [Fact]
    public void ToStringDoesNotLeakCiphertext()
    {
        var secret = EncryptedSecret.Create("super-secret-cipher").Value;

        Assert.DoesNotContain("super-secret-cipher", secret.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        Assert.Equal(EncryptedSecret.Create("x").Value, EncryptedSecret.Create("x").Value);
        Assert.NotEqual(EncryptedSecret.Create("x").Value, EncryptedSecret.Create("y").Value);
    }
}
