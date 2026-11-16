using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Auth;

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
    public void AddDomainRegistersTheApplicationServicesAndNoInfrastructureAdapters()
    {
        var services = new ServiceCollection();

        services.AddDomain();

        Assert.Contains(services, d => d.ServiceType == typeof(AuthService));
        Assert.Contains(services, d => d.ServiceType == typeof(BootstrapAdminService));
        Assert.Contains(services, d => d.ServiceType == typeof(TaskPilot.Domain.Tasks.Commands.TaskCommands));
        Assert.Contains(services, d => d.ServiceType == typeof(TaskPilot.Domain.Tasks.Commands.CommentCommands));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IPasswordHasher));
    }
}
