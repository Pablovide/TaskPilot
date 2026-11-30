namespace TaskPilot.Domain.Tests.Common.Conventions;

public class PortConventionTests
{
    [Fact]
    public void EveryAggregateRootHasARepositoryPortInItsOwnNamespace()
    {
        foreach (var root in DomainAssembly.AggregateRoots)
        {
            var port = DomainAssembly.TopLevelTypes.SingleOrDefault(t => t.Name == $"I{root.Name}Repository");

            Assert.True(port is { IsInterface: true }, $"I{root.Name}Repository is missing.");
            Assert.Equal(root.Namespace, port.Namespace);
        }
    }

    [Fact]
    public void RepositoryPortsOfRootsWithAnIdExposeGetByIdAndAdd()
    {
        var exceptions = new[] { "AiProviderConfig", "ActivityEntry" };

        foreach (var root in DomainAssembly.AggregateRoots.Where(r => !exceptions.Contains(r.Name)))
        {
            var port = DomainAssembly.Named($"I{root.Name}Repository");
            var idType = root.GetProperty("Id")!.PropertyType;

            Assert.NotNull(port.GetMethod("GetByIdAsync", [idType, typeof(CancellationToken)]));
            Assert.NotNull(port.GetMethod("AddAsync", [root, typeof(CancellationToken)]));
        }
    }

    [Fact]
    public void AiProviderConfigPortIsSingletonShaped()
    {
        var port = DomainAssembly.Named("IAiProviderConfigRepository");

        Assert.NotNull(port.GetMethod("GetAsync", [typeof(CancellationToken)]));
        Assert.Null(port.GetMethod("GetByIdAsync"));
    }

    [Fact]
    public void ActivityEntryPortIsAppendOnly()
    {
        var methods = DomainAssembly.Named("IActivityEntryRepository")
            .GetMethods()
            .Select(m => m.Name)
            .Order();

        Assert.Equal(["AddAsync", "GetByTaskAsync"], methods);
    }

    [Fact]
    public void PortsAreAsynchronous()
    {
        var ports = DomainAssembly.TopLevelTypes
            .Where(t => t.IsInterface && t.Name.EndsWith("Repository", StringComparison.Ordinal));

        foreach (var method in ports.SelectMany(p => p.GetMethods()))
        {
            Assert.True(
                typeof(Task).IsAssignableFrom(method.ReturnType),
                $"{method.DeclaringType!.Name}.{method.Name} must return a Task.");
        }
    }

    [Fact]
    public void DomainContainsNoRepositoryImplementations()
    {
        var implementations = DomainAssembly.TopLevelTypes
            // 3.5b G4: SyncRepository is an integration message ("sync this repository"), not a persistence repository.
            .Where(t => !t.IsInterface && t.Name.EndsWith("Repository", StringComparison.Ordinal)
                && t != typeof(TaskPilot.Domain.Common.Messaging.SyncRepository));

        Assert.Empty(implementations);
    }

    [Fact]
    public void UnitOfWorkLivesInCommonPrimitives()
    {
        var unitOfWork = DomainAssembly.Named("IUnitOfWork");

        Assert.True(unitOfWork.IsInterface);
        Assert.Equal("TaskPilot.Domain.Common.Primitives", unitOfWork.Namespace);
        Assert.NotNull(unitOfWork.GetMethod("SaveChangesAsync"));
    }
}
