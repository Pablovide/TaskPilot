using System.Runtime.CompilerServices;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public class IdConventionTests
{
    private const string IdNamespace = "TaskPilot.Domain.Common.Ids";

    private static readonly string[] RequiredIds = ["UserId", "TeamId", "ProjectId", "TaskItemId", "CommentId"];

    private static IEnumerable<Type> IdTypes() => DomainAssembly.TopLevelTypes.Where(t => t.Namespace == IdNamespace);

    [Fact]
    public void SpecifiedIdsExist()
    {
        var names = IdTypes().Select(t => t.Name).ToList();

        Assert.All(RequiredIds, required => Assert.Contains(required, names));
        Assert.Equal(19, names.Count);
    }

    [Fact]
    public void EveryIdIsAReadonlyRecordStructWrappingAGuid()
    {
        foreach (var type in IdTypes())
        {
            Assert.True(type.IsValueType, type.Name);
            Assert.True(type.IsDefined(typeof(IsReadOnlyAttribute), inherit: false), $"{type.Name} must be readonly.");
            Assert.True(type.GetMethod("PrintMembers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) is not null, $"{type.Name} must be a record.");
            Assert.Equal(typeof(Guid), type.GetProperty("Value")?.PropertyType);
        }
    }

    [Fact]
    public void IdTypesLiveOnlyInCommon()
    {
        var misplaced = DomainAssembly.TopLevelTypes
            .Where(t => t.IsValueType && t.Name.EndsWith("Id", StringComparison.Ordinal) && t.Namespace != IdNamespace);

        Assert.Empty(misplaced);
    }
}
