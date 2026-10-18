using System.Reflection;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity;

namespace TaskPilot.Domain.Tests.Identity;

public class IdentityErrorsTests
{
    private static List<DomainError> AllErrors() =>
        [.. typeof(IdentityErrors)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(DomainError))
            .Select(f => (DomainError)f.GetValue(null)!)];

    [Fact]
    public void CatalogIsNotEmpty()
    {
        Assert.NotEmpty(AllErrors());
    }

    [Fact]
    public void CodesFollowModuleReasonFormat()
    {
        Assert.All(AllErrors(), e => Assert.StartsWith("Identity.", e.Code, StringComparison.Ordinal));
    }

    [Fact]
    public void CodesAreUnique()
    {
        var errors = AllErrors();

        Assert.Equal(errors.Count, errors.Select(e => e.Code).Distinct().Count());
    }

    [Fact]
    public void DescriptionsAreNotEmpty()
    {
        Assert.All(AllErrors(), e => Assert.False(string.IsNullOrWhiteSpace(e.Description)));
    }
}
