using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Common;

public class ConcurrencyErrorsTests
{
    [Fact]
    public void PreconditionRequiredIsDocumentedAs428()
    {
        Assert.Equal("Concurrency.PreconditionRequired", ConcurrencyErrors.PreconditionRequired.Code);
        Assert.Equal(ErrorType.PreconditionRequired, ConcurrencyErrors.PreconditionRequired.Type);
    }

    [Fact]
    public void PreconditionFailedIsDocumentedAs412()
    {
        Assert.Equal("Concurrency.PreconditionFailed", ConcurrencyErrors.PreconditionFailed.Code);
        Assert.Equal(ErrorType.PreconditionFailed, ConcurrencyErrors.PreconditionFailed.Type);
    }

    [Fact]
    public void ConflictIsAGenericConflict()
    {
        Assert.Equal("Concurrency.Conflict", ConcurrencyErrors.Conflict.Code);
        Assert.Equal(ErrorType.Conflict, ConcurrencyErrors.Conflict.Type);
    }

    [Fact]
    public void EveryErrorHasADescription()
    {
        Assert.All(
            new[] { ConcurrencyErrors.PreconditionRequired, ConcurrencyErrors.PreconditionFailed, ConcurrencyErrors.Conflict },
            e => Assert.False(string.IsNullOrWhiteSpace(e.Description)));
    }
}
