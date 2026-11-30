using System.Text;
using Xunit.Abstractions;
using static TaskPilot.Api.Tests.Infrastructure.Git.Context.ContextTestSupport;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Context;

/// <summary>
/// Token counts of one fixed fixture repository at three budgets, for the WS3 report. Run with
/// <c>--logger "console;verbosity=detailed"</c> to see them.
/// </summary>
public sealed class RepositoryContextBudgetReportTests(ITestOutputHelper output)
{
    private static readonly string[] Areas = ["Orders", "Payments", "Catalog", "Customers", "Shipping", "Billing"];

    private static readonly string[] Roles = ["Controller", "Service", "Repository", "Validator", "Mapper", "Options"];

    [Theory]
    [InlineData(2_000)]
    [InlineData(8_000)]
    [InlineData(32_000)]
    public void TokensUsedOnTheFixtureRepository(int budget)
    {
        using var repository = new BareRepositoryFixture();
        var files = Fixture();
        repository.Commit("main", files);

        var result = Success(Build(repository.Path, "validate the payment of an order", budget));

        output.WriteLine(
            $"fixture: {files.Length} files, {files.Sum(file => file.Content.Length)} characters; budget {budget}: "
            + $"used {result.TokensUsed}, files {result.Files.Count} ({result.Files.Count(file => file.Truncated)} cut), "
            + $"omitted {result.Omitted}");
        Assert.InRange(result.TokensUsed, budget / 2, budget);
        Assert.Equal("README.md", result.Files[0].Path);
        // The best matches have a query word in their file name.
        Assert.Matches(@"(Order|Payment)[A-Za-z]+\.cs$", result.Files[1].Path);
    }

    private static (string Path, string Content)[] Fixture()
    {
        var files = new List<(string, string)>
        {
            ("README.md", "# Shop\n\n" + string.Concat(Enumerable.Repeat("The shop takes orders and charges payments.\n", 60))),
            ("package-lock.json", new string('x', 50_000)),
            (".env", "TOKEN=fake\n"),
        };
        foreach (var area in Areas)
        {
            foreach (var role in Roles)
            {
                var name = area.TrimEnd('s') + role;
                files.Add(($"src/Shop/{area}/{name}.cs", Source(area, name, methods: 8 + (3 * (name.Length % 7)))));
            }

            files.Add(($"tests/Shop.Tests/{area}/{area}Tests.cs", Source(area, area + "Tests", methods: 30)));
            files.Add(($"docs/{area.ToLowerInvariant()}.md", $"# {area}\n\nHow {area.ToLowerInvariant()} work in the shop.\n"));
        }

        return [.. files];
    }

    private static string Source(string area, string name, int methods)
    {
        var text = new StringBuilder($"namespace Shop.{area};\n\npublic sealed class {name}\n{{\n");
        for (var i = 0; i < methods; i++)
        {
            var number = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            text.Append("    public bool Check").Append(number).Append("(int amount)\n    {\n")
                .Append("        // Validate the order before the payment.\n")
                .Append("        return amount > ").Append(number).Append(";\n    }\n\n");
        }

        return text.Append("}\n").ToString();
    }
}
