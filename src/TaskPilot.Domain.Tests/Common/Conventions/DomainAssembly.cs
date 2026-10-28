using System.Reflection;
using System.Runtime.CompilerServices;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Domain.Tests.Common.Conventions;

internal static class DomainAssembly
{
    public const string RootNamespace = "TaskPilot.Domain";

    /// <summary>TaskPilot.Domain.Contracts: model, value objects, ports.</summary>
    public static Assembly Assembly { get; } = typeof(IDomainEvent).Assembly;

    /// <summary>TaskPilot.Domain.Impl: application services.</summary>
    public static Assembly ImplAssembly { get; } = typeof(AuthService).Assembly;

    public static IReadOnlyList<Assembly> Assemblies { get; } = [Assembly, ImplAssembly];

    public static IReadOnlyList<Type> AllTypes { get; } = Assemblies.SelectMany(a => a.GetTypes()).ToList();

    public static IReadOnlyList<Type> TopLevelTypes { get; } = AllTypes
        .Where(t => !t.IsNested && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
        .ToList();

    public static IReadOnlyList<Type> Entities { get; } = TopLevelTypes
        .Where(t => !t.IsAbstract && DerivesFromOpenGeneric(t, typeof(Entity<>)))
        .ToList();

    public static IReadOnlyList<Type> AggregateRoots { get; } = Entities
        .Where(t => DerivesFromOpenGeneric(t, typeof(AggregateRoot<>)))
        .ToList();

    public static IReadOnlyList<Type> DomainEvents { get; } = TopLevelTypes
        .Where(t => !t.IsInterface && typeof(IDomainEvent).IsAssignableFrom(t))
        .ToList();

    public static bool DerivesFromOpenGeneric(Type type, Type openGeneric)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == openGeneric)
            {
                return true;
            }
        }

        return false;
    }

    public static Type Named(string name) => TopLevelTypes.Single(t => t.Name == name);

    public static string ModuleOf(Type type)
    {
        var parts = (type.Namespace ?? string.Empty).Split('.');

        return parts.Length > 2 ? parts[2] : string.Empty;
    }
}
