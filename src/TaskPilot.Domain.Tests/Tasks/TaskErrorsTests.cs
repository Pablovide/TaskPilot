using System.Reflection;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Domain.Tests.Tasks;

public class TaskErrorsTests
{
    private static List<DomainError> All() => typeof(TaskErrors)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(DomainError))
        .Select(f => (DomainError)f.GetValue(null)!)
        .ToList();

    [Fact]
    public void CatalogIsNotEmpty()
    {
        Assert.NotEmpty(All());
    }

    [Fact]
    public void CodesAreUnique()
    {
        var codes = All().Select(e => e.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void CodesUseTasksPrefixAndHaveDescriptions()
    {
        foreach (var error in All())
        {
            Assert.StartsWith("Tasks.", error.Code, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(error.Description));
        }
    }

    [Fact]
    public void InvalidTransitionCodeIsStable()
    {
        Assert.Equal("Tasks.InvalidTransition", TaskErrors.InvalidTransition.Code);
    }
}
