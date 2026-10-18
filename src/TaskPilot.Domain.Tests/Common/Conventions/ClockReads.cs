using System.Reflection;

namespace TaskPilot.Domain.Tests.Common.Conventions;

/// <summary>Scans method IL for calls that read the system clock.</summary>
internal static class ClockReads
{
    private const byte Call = 0x28;
    private const byte CallVirt = 0x6F;

    private static readonly string[] ClockTypes = ["System.DateTime", "System.DateTimeOffset", "System.TimeProvider"];

    private static readonly string[] ClockMembers = ["get_Now", "get_UtcNow", "get_Today", "GetUtcNow", "GetLocalNow"];

    public static IReadOnlyList<string> In(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return [];
        }

        var typeArguments = method.DeclaringType is { IsGenericType: true } ? method.DeclaringType.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        var found = new List<string>();

        for (var i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] is not (Call or CallVirt))
            {
                continue;
            }

            var token = BitConverter.ToInt32(il, i + 1);
            MethodBase? target;
            try
            {
                target = method.Module.ResolveMethod(token, typeArguments, methodArguments);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (target?.DeclaringType is { FullName: { } typeName }
                && ClockTypes.Contains(typeName)
                && ClockMembers.Contains(target.Name))
            {
                found.Add($"{typeName}.{target.Name}");
            }
        }

        return found;
    }

    public static IEnumerable<MethodBase> AllMethods(Type type) => type
        .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Cast<MethodBase>()
        .Concat(type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly));
}
