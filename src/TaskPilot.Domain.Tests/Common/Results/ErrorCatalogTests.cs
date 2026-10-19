using System.Reflection;
using System.Text.RegularExpressions;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Common.Results;

public partial class ErrorCatalogTests
{
    private static readonly (string Catalog, string Prefix)[] Catalogs =
    [
        ("CommonErrors", "Common."),
        ("IdentityErrors", "Identity."),
        ("ProjectErrors", "Projects."),
        ("TaskErrors", "Tasks."),
        ("AgentErrors", "Agents."),
        ("RefinementErrors", "Refinement."),
    ];

    [GeneratedRegex(@"^[A-Z][A-Za-z]+\.[A-Z][A-Za-z0-9]+$")]
    private static partial Regex ModuleReason();

    public static TheoryData<string, string> CatalogData()
    {
        var data = new TheoryData<string, string>();
        foreach (var (catalog, prefix) in Catalogs)
        {
            data.Add(catalog, prefix);
        }

        return data;
    }

    private static List<DomainError> Errors(string catalog) =>
        Conventions.DomainAssembly.Named(catalog)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (DomainError)f.GetValue(null)!)
            .ToList();

    [Theory]
    [MemberData(nameof(CatalogData))]
    public void CatalogIsStaticAndHoldsOnlyDomainErrors(string catalog, string prefix)
    {
        var type = Conventions.DomainAssembly.Named(catalog);

        Assert.True(type.IsAbstract && type.IsSealed, $"{catalog} must be static.");
        Assert.All(
            type.GetFields(BindingFlags.Public | BindingFlags.Static),
            field => Assert.Equal(typeof(DomainError), field.FieldType));
        Assert.NotEmpty(Errors(catalog));
        Assert.NotNull(prefix);
    }

    [Theory]
    [MemberData(nameof(CatalogData))]
    public void CodesUseTheModuleReasonFormatWithTheCatalogPrefix(string catalog, string prefix)
    {
        foreach (var error in Errors(catalog))
        {
            Assert.StartsWith(prefix, error.Code, StringComparison.Ordinal);
            Assert.Matches(ModuleReason(), error.Code);
            Assert.False(string.IsNullOrWhiteSpace(error.Description), error.Code);
            Assert.NotEqual(DomainError.None, error);
        }
    }

    [Fact]
    public void CodesAreUniqueAcrossEveryCatalog()
    {
        var codes = Catalogs.SelectMany(c => Errors(c.Catalog)).Select(e => e.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void EveryErrorHasAKnownErrorType()
    {
        var errors = Catalogs.SelectMany(c => Errors(c.Catalog));

        Assert.All(errors, e => Assert.True(Enum.IsDefined(e.Type), e.Code));
    }
}
