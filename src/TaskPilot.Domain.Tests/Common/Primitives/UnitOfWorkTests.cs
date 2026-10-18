using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Primitives;

public class UnitOfWorkTests
{
    [Fact]
    public async Task SaveChangesAsyncCanBeCalledWithoutToken()
    {
        Assert.Equal(3, await SaveAsync(new FakeUnitOfWork()));
    }

    public static Task<int> SaveAsync(IUnitOfWork unitOfWork) => unitOfWork.SaveChangesAsync();
}
