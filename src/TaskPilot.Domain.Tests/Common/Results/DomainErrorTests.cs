using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Common.Results;

public class DomainErrorTests
{
    [Fact]
    public void NoneHasEmptyCodeAndDescription()
    {
        Assert.Equal(string.Empty, DomainError.None.Code);
        Assert.Equal(string.Empty, DomainError.None.Description);
    }

    [Fact]
    public void ConstructorDefaultsTypeToFailure()
    {
        var error = new DomainError("Mod.Reason", "text");

        Assert.Equal(ErrorType.Failure, error.Type);
    }

    [Theory]
    [InlineData(ErrorType.Failure)]
    [InlineData(ErrorType.Validation)]
    [InlineData(ErrorType.NotFound)]
    [InlineData(ErrorType.Conflict)]
    [InlineData(ErrorType.Forbidden)]
    public void FactoriesSetMatchingType(ErrorType type)
    {
        var error = type switch
        {
            ErrorType.Failure => DomainError.Failure("A.B", "d"),
            ErrorType.Validation => DomainError.Validation("A.B", "d"),
            ErrorType.NotFound => DomainError.NotFound("A.B", "d"),
            ErrorType.Conflict => DomainError.Conflict("A.B", "d"),
            _ => DomainError.Forbidden("A.B", "d"),
        };

        Assert.Equal(type, error.Type);
        Assert.Equal("A.B", error.Code);
        Assert.Equal("d", error.Description);
    }

    [Fact]
    public void EqualityIsByValue()
    {
        Assert.Equal(DomainError.Validation("A.B", "d"), DomainError.Validation("A.B", "d"));
        Assert.NotEqual(DomainError.Validation("A.B", "d"), DomainError.Conflict("A.B", "d"));
    }
}
