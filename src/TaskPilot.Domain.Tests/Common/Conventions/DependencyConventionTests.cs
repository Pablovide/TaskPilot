using System.Reflection;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public class DependencyConventionTests
{
    private const string AllowedPackage = "Microsoft.Extensions.DependencyInjection.Abstractions";
    private const string ContractsAssembly = "TaskPilot.Domain.Contracts";

    private const BindingFlags AllMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    [Fact]
    public void DomainReferencesOnlyTheBclAndDependencyInjectionAbstractions()
    {
        var references = DomainAssembly.Assemblies.SelectMany(a => a.GetReferencedAssemblies())
            .Select(a => a.Name!)
            .Where(name => name != AllowedPackage && name != ContractsAssembly && name != "netstandard" && name != "mscorlib"
                && !name.StartsWith("System", StringComparison.Ordinal));

        Assert.Empty(references);
    }

    [Fact]
    public void ModulesDependOnlyOnThemselvesAndCommon()
    {
        var violations = new List<string>();

        foreach (var type in DomainAssembly.AllTypes)
        {
            var module = DomainAssembly.ModuleOf(type);
            foreach (var used in SignatureTypes(type))
            {
                var usedModule = used.Namespace is { } ns && ns.StartsWith(DomainAssembly.RootNamespace + ".", StringComparison.Ordinal)
                    ? DomainAssembly.ModuleOf(used)
                    : string.Empty;

                if (usedModule.Length > 0 && usedModule != module && usedModule != "Common")
                {
                    violations.Add($"{type.FullName} -> {used.FullName}");
                }
            }
        }

        Assert.Empty(violations.Distinct());
    }

    [Fact]
    public void CommonDoesNotDependOnAnyOtherModule()
    {
        var violations = DomainAssembly.AllTypes
            .Where(t => DomainAssembly.ModuleOf(t) == "Common")
            .SelectMany(t => SignatureTypes(t).Select(used => (Type: t, Used: used)))
            .Where(pair => pair.Used.Namespace is { } ns
                && ns.StartsWith(DomainAssembly.RootNamespace + ".", StringComparison.Ordinal)
                && DomainAssembly.ModuleOf(pair.Used) != "Common")
            .Select(pair => $"{pair.Type.FullName} -> {pair.Used.FullName}");

        Assert.Empty(violations.Distinct());
    }

    [Fact]
    public void DomainNeverReadsTheSystemClock()
    {
        var reads = DomainAssembly.AllTypes
            .SelectMany(ClockReads.AllMethods)
            .SelectMany(method => ClockReads.In(method).Select(call => $"{method.DeclaringType!.FullName}.{method.Name} calls {call}"));

        Assert.Empty(reads);
    }

    [Fact]
    public void ClockReadScannerDetectsUtcNowCalls()
    {
        var method = typeof(DependencyConventionTests).GetMethod(nameof(ReadsTheClock), AllMembers)!;

        Assert.Equal(["System.DateTimeOffset.get_UtcNow"], ClockReads.In(method));
    }

    private static DateTimeOffset ReadsTheClock() => DateTimeOffset.UtcNow;

    private static IEnumerable<Type> SignatureTypes(Type type)
    {
        var used = new List<Type>();
        if (type.BaseType is not null)
        {
            used.Add(type.BaseType);
        }

        used.AddRange(type.GetInterfaces());

        foreach (var field in type.GetFields(AllMembers))
        {
            used.Add(field.FieldType);
        }

        foreach (var constructor in type.GetConstructors(AllMembers))
        {
            used.AddRange(constructor.GetParameters().Select(p => p.ParameterType));
        }

        foreach (var method in type.GetMethods(AllMembers))
        {
            used.Add(method.ReturnType);
            used.AddRange(method.GetParameters().Select(p => p.ParameterType));
        }

        return used.SelectMany(Flatten);
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        if (type.HasElementType)
        {
            return Flatten(type.GetElementType()!);
        }

        return type.IsGenericType
            ? type.GetGenericArguments().SelectMany(Flatten).Append(type.GetGenericTypeDefinition())
            : [type];
    }
}
