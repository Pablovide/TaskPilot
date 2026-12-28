using System.Collections;
using System.Reflection;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public class EntityConventionTests
{
    private static readonly string[] RootNames =
    [
        "User", "Team", "Project", "TaskItem", "ActivityEntry", "AiProviderConfig", "RefinementRound", "AgentRun",
        "AgentDelivery",
    ];

    private static readonly string[] ChildNames =
    [
        "RefreshToken", "TeamMember", "ProjectAccess", "RepositoryLink", "Comment", "TaskLink", "Attachment",
        "Reassignment", "Checkpoint", "TaskSummary", "RefinementQuestion", "StageExecution", "ChangeProposal",
    ];

    private static readonly string[] AppendOnlyNames = ["Checkpoint", "TaskSummary", "Reassignment", "ActivityEntry"];

    [Fact]
    public void AggregateRootsAreExactlyTheSpecifiedRoots()
    {
        var names = DomainAssembly.AggregateRoots.Select(t => t.Name).Order();

        Assert.Equal(RootNames.Order(), names);
    }

    [Fact]
    public void ChildEntitiesAreEntitiesAndNeverAggregateRoots()
    {
        var children = DomainAssembly.Entities.Where(t => !DomainAssembly.AggregateRoots.Contains(t));

        Assert.Equal(ChildNames.Order(), children.Select(t => t.Name).Order());
    }

    [Fact]
    public void EntitiesAreSealed()
    {
        Assert.All(DomainAssembly.Entities, t => Assert.True(t.IsSealed, t.Name));
    }

    [Fact]
    public void EntitiesExposeNoPublicConstructors()
    {
        foreach (var type in DomainAssembly.Entities)
        {
            Assert.True(
                type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length == 0,
                $"{type.Name} must be created through its factory.");
        }
    }

    [Fact]
    public void EntitiesHaveAPrivateParameterlessConstructorForTheFutureOrm()
    {
        foreach (var type in DomainAssembly.Entities)
        {
            var constructor = type.GetConstructor(
                BindingFlags.NonPublic | BindingFlags.Instance, binder: null, Type.EmptyTypes, modifiers: null);

            Assert.True(constructor is { IsPrivate: true }, $"{type.Name} needs a private parameterless constructor.");
        }
    }

    [Fact]
    public void EntitiesHaveNoPublicSetters()
    {
        foreach (var type in DomainAssembly.Entities)
        {
            var publicSetters = type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.SetMethod is { IsPublic: true })
                .Select(p => p.Name);

            Assert.Empty(publicSetters);
        }
    }

    [Fact]
    public void EntitiesExposeCollectionsOnlyAsReadOnlyLists()
    {
        foreach (var type in DomainAssembly.Entities)
        {
            var collections = type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(p.PropertyType));

            foreach (var property in collections)
            {
                Assert.True(
                    property.PropertyType.IsGenericType
                    && property.PropertyType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>),
                    $"{type.Name}.{property.Name} must be IReadOnlyList<T>.");
            }
        }
    }

    [Fact]
    public void AppendOnlyEntitiesDeclareNoPublicMethods()
    {
        foreach (var name in AppendOnlyNames)
        {
            var methods = DomainAssembly.Named(name)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .Select(m => m.Name);

            Assert.Empty(methods);
        }
    }

    [Fact]
    public void TaskItemOnlyAppendsToMemoryAndNeverEditsOrRemovesIt()
    {
        var memoryMethods = DomainAssembly.Named("TaskItem")
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Where(m => m.Name.Contains("Checkpoint", StringComparison.Ordinal)
                || m.Name.Contains("Summary", StringComparison.Ordinal)
                || m.Name.Contains("Reassignment", StringComparison.Ordinal))
            .Select(m => m.Name)
            .Order();

        Assert.Equal(["AddCheckpoint", "AddSummary"], memoryMethods);
    }
}
