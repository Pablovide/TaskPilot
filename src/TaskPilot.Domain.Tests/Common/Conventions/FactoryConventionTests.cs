using System.Reflection;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public class FactoryConventionTests
{
    [Fact]
    public void EveryAggregateRootIsCreatedThroughAStaticFactoryReturningAResult()
    {
        foreach (var root in DomainAssembly.AggregateRoots)
        {
            var factories = root
                .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.ReturnType.IsGenericType);

            Assert.NotEmpty(factories);
            Assert.All(
                factories,
                factory => Assert.Equal(typeof(Result<>), factory.ReturnType.GetGenericTypeDefinition()));
        }
    }

    [Fact]
    public void FactoriesNeverReturnTheAggregateDirectly()
    {
        foreach (var root in DomainAssembly.AggregateRoots)
        {
            var direct = root
                .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.ReturnType == root);

            Assert.Empty(direct);
        }
    }

    [Fact]
    public void FactoriesNeverTakeTheClockOnlyAnExplicitNow()
    {
        foreach (var root in DomainAssembly.AggregateRoots)
        {
            var clocks = root
                .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetParameters())
                .Where(p => p.ParameterType == typeof(TimeProvider));

            Assert.Empty(clocks);
        }
    }
}
