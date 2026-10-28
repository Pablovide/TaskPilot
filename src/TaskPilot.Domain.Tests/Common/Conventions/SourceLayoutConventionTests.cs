using System.Text.RegularExpressions;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public partial class SourceLayoutConventionTests
{
    [GeneratedRegex(@"^public\s+(?:(?:sealed|static|abstract|readonly|partial)\s+)*(?:class|record\s+struct|record|struct|enum|interface)\s", RegexOptions.Multiline)]
    private static partial Regex PublicTopLevelType();

    [GeneratedRegex(@"^namespace\s+([\w.]+);", RegexOptions.Multiline)]
    private static partial Regex FileScopedNamespace();

    [GeneratedRegex(@"^\s*namespace\s+[\w.]+\s*\{", RegexOptions.Multiline)]
    private static partial Regex BlockNamespace();

    private static readonly string[] ProjectNames = ["TaskPilot.Domain.Contracts", "TaskPilot.Domain.Impl"];

    private static List<string> DomainDirectories() => ProjectNames.Select(DomainDirectory).ToList();

    private static string DomainDirectory(string project)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, project);
            if (File.Exists(Path.Combine(candidate, project + ".csproj")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException($"{project} source folder not found above the test output.");
    }

    private static List<(string Root, string File)> SourceFilesByRoot()
    {
        var separator = Path.DirectorySeparatorChar;

        return DomainDirectories()
            .SelectMany(root => Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Select(f => (Root: root, File: f)))
            .Where(x => !x.File.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                && !x.File.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .ToList();
    }

    private static List<string> SourceFiles() => SourceFilesByRoot().Select(x => x.File).ToList();

    [Fact]
    public void SourceFilesAreFound()
    {
        Assert.True(SourceFiles().Count > 100);
    }

    [Fact]
    public void EachFileDeclaresAtMostOnePublicType()
    {
        var offenders = SourceFiles()
            .Where(f => PublicTopLevelType().Count(File.ReadAllText(f)) > 1)
            .Select(Path.GetFileName);

        Assert.Empty(offenders);
    }

    [Fact]
    public void FilesUseFileScopedNamespaces()
    {
        foreach (var file in SourceFiles())
        {
            var text = File.ReadAllText(file);

            Assert.False(BlockNamespace().IsMatch(text), $"{Path.GetFileName(file)} uses a block namespace.");
        }
    }

    [Fact]
    public void NamespaceMatchesFolder()
    {
        var mismatches = new List<string>();

        foreach (var (root, file) in SourceFilesByRoot())
        {
            var match = FileScopedNamespace().Match(File.ReadAllText(file));
            if (!match.Success)
            {
                continue;
            }

            var relative = Path.GetRelativePath(root, Path.GetDirectoryName(file)!);
            var expected = relative == "."
                ? DomainAssembly.RootNamespace
                : $"{DomainAssembly.RootNamespace}.{relative.Replace(Path.DirectorySeparatorChar, '.')}";

            if (match.Groups[1].Value != expected)
            {
                mismatches.Add($"{Path.GetFileName(file)}: {match.Groups[1].Value} != {expected}");
            }
        }

        Assert.Empty(mismatches);
    }

    [Fact]
    public void ModulesAreTheSpecifiedFolders()
    {
        var modules = DomainDirectories().SelectMany(Directory.EnumerateDirectories)
            .Select(Path.GetFileName)
            .Where(name => name is not ("obj" or "bin"))
            .Distinct()
            .Order();

        Assert.Equal(["Agents", "Common", "Identity", "Projects", "Tasks"], modules);
    }
}
