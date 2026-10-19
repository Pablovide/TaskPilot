using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Domain.Tests;

public class DomainServiceCollectionExtensionsTests
{
    [Fact]
    public void AddDomainReturnsTheSameCollectionForChaining()
    {
        var services = new ServiceCollection();

        var result = services.AddDomain();

        Assert.Same(services, result);
    }

    [Fact]
    public void AddDomainRegistersNothingBecauseTheDomainHasNoImplementations()
    {
        var services = new ServiceCollection();

        services.AddDomain();

        Assert.Empty(services);
    }
}
