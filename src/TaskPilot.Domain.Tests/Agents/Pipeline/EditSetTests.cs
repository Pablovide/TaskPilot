using System.Diagnostics;
using System.Text;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Pipeline.Edits;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

// DECISION (as WS0 DECISION 1): test names drop the brief's underscores because CA1707 is an error; same words, same order.
public class EditSetTests
{
    private const int Cap = PipelineOptions.DefaultMaxEditBytes;

    internal static RepositoryFileState Present(string path, string content) => new(path, FileStatus.Present, content);

    internal static RepositoryFileState Missing(string path) => new(path, FileStatus.Missing, null);

    internal static ProposedEdit Modify(string path, string search, string? replace) => new(path, EditKind.Modify, search, replace, null);

    internal static ProposedEdit Create(string path, string content) => new(path, EditKind.Create, null, null, content);

    internal static ProposedEdit Delete(string path) => new(path, EditKind.Delete, null, null, null);

    private static FileChange Single(EditSetResult result)
    {
        Assert.True(result.IsValid, result.Error);
        return Assert.Single(result.Changes);
    }

    private static string Error(EditSetResult result)
    {
        Assert.False(result.IsValid);
        Assert.Empty(result.Changes);
        return result.Summary!;
    }

    [Fact]
    public void ModifySearchOnceReplaced()
    {
        var change = Single(EditSet.Apply([Modify("README", "Hello World!", "Hello TaskPilot!")], [Present("README", "Hello World!\n")], Cap));

        Assert.Equal(EditKind.Modify, change.Kind);
        Assert.Equal("Hello World!\n", change.OldContent);
        Assert.Equal("Hello TaskPilot!\n", change.NewContent);
        Assert.Equal(1, change.EditCount);
    }

    [Fact]
    public void ModifyRawSearchWithGenericsAndAndAndReplaced()
    {
        var file = "if (a && b) { var x = new List<int>(); }\n";
        var change = Single(EditSet.Apply([Modify("src/A.cs", "new List<int>()", "new List<long>()")], [Present("src/A.cs", file)], Cap));

        Assert.Equal("if (a && b) { var x = new List<long>(); }\n", change.NewContent);
    }

    [Fact]
    public void ModifyEscapedSearchCopiedFromThePromptIsDecoded()
    {
        // R1-01: the files section reaches the model escaped; a faithful copy of it still edits the raw file, replacement decoded.
        var file = "if (a && b) { var x = new List<int>(); }\n";
        var change = Single(EditSet.Apply(
            [Modify("src/A.cs", "if (a &amp;&amp; b) { var x = new List&lt;int&gt;(); }", "if (a &amp;&amp; c) { var x = new List&lt;long&gt;(); }")],
            [Present("src/A.cs", file)], Cap));

        Assert.Equal("if (a && c) { var x = new List<long>(); }\n", change.NewContent);
    }

    [Fact]
    public void ModifyLiteralEntityInFileIsNotDecoded()
    {
        // A file that really contains "&lt;" (HTML) is matched literally first, so the decoded fallback never changes its meaning.
        var change = Single(EditSet.Apply([Modify("index.html", "a &lt; b", "a &lt; c")], [Present("index.html", "<p>a &lt; b</p>\n")], Cap));

        Assert.Equal("<p>a &lt; c</p>\n", change.NewContent);
    }

    [Fact]
    public void ModifySearchMissingRejected()
    {
        var error = Error(EditSet.Apply([Modify("README", "Goodbye", "x")], [Present("README", "Hello World!\n")], Cap));

        Assert.Equal("Edit #1 (README): SearchNotFound", error);
    }

    [Fact]
    public void ModifySearchAmbiguousRejected()
    {
        var error = Error(EditSet.Apply([Modify("a.txt", "x = 1", "x = 2")], [Present("a.txt", "x = 1\ny = 2\nx = 1\n")], Cap));
        Assert.StartsWith("Edit #1 (a.txt): SearchAmbiguous", error, StringComparison.Ordinal);

        // Overlapping occurrences are ambiguous too.
        Assert.False(EditSet.Apply([Modify("a.txt", "aa", "b")], [Present("a.txt", "aaa")], Cap).IsValid);
    }

    [Fact]
    public void ModifyEmptyReplaceDeletesText()
    {
        var change = Single(EditSet.Apply([Modify("a.txt", "remove me\n", "")], [Present("a.txt", "keep\nremove me\nkeep too\n")], Cap));
        Assert.Equal("keep\nkeep too\n", change.NewContent);

        // A null replace is not an empty one.
        var error = Error(EditSet.Apply([Modify("a.txt", "keep\n", null)], [Present("a.txt", "keep\n")], Cap));
        Assert.StartsWith("Edit #1 (a.txt): replace is required", error, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateExistingPathRejected()
    {
        var error = Error(EditSet.Apply([Create("README", "new\n")], [Present("README", "old\n")], Cap));
        Assert.Equal("Edit #1 (README): the file already exists (use modify)", error);

        Assert.Equal(
            "Edit #1 (new.txt): content is required for create",
            Error(EditSet.Apply([Create("new.txt", string.Empty)], [Missing("new.txt")], Cap)));
    }

    [Fact]
    public void CreateNewFileDiffFromDevNull()
    {
        var change = Single(EditSet.Apply([Create("docs/new.md", "one\ntwo\n")], [Missing("docs/new.md")], Cap));
        Assert.Equal(EditKind.Create, change.Kind);
        Assert.Null(change.OldContent);

        Assert.Equal(
            "diff --git a/docs/new.md b/docs/new.md\n"
            + "new file mode 100644\n"
            + "--- /dev/null\n"
            + "+++ b/docs/new.md\n"
            + "@@ -0,0 +1,2 @@\n"
            + "+one\n"
            + "+two\n",
            UnifiedDiffRenderer.Render([change]));
    }

    [Fact]
    public void DeleteMissingPathRejected()
    {
        Assert.Equal(
            "Edit #1 (gone.txt): the file does not exist",
            Error(EditSet.Apply([Delete("gone.txt")], [Missing("gone.txt")], Cap)));
    }

    [Fact]
    public void DeleteDiffToDevNull()
    {
        var change = Single(EditSet.Apply([Delete("old.txt")], [Present("old.txt", "bye\n")], Cap));
        Assert.Equal(EditKind.Delete, change.Kind);
        Assert.Null(change.NewContent);

        Assert.Equal(
            "diff --git a/old.txt b/old.txt\n"
            + "deleted file mode 100644\n"
            + "--- a/old.txt\n"
            + "+++ /dev/null\n"
            + "@@ -1 +0,0 @@\n"
            + "-bye\n",
            UnifiedDiffRenderer.Render([change]));
    }

    [Theory]
    [InlineData("/etc/passwd", "the path must be relative to the repository root")]
    [InlineData("C:/Windows/win.ini", "the path must be relative to the repository root")]
    [InlineData("src/../../secret", "the path must not contain empty, '.' or '..' segments")]
    [InlineData("../outside.txt", "the path must not contain empty, '.' or '..' segments")]
    [InlineData("src//double.txt", "the path must not contain empty, '.' or '..' segments")]
    [InlineData(".git/config", "the path must not point into .git/")]
    [InlineData("sub/.GIT/hooks/pre-commit", "the path must not point into .git/")]
    [InlineData("src\\win.txt", "the path must use '/' separators")]
    [InlineData("", "the path is empty")]
    public void PathTraversalAbsoluteGitRejected(string path, string rule)
    {
        var error = Error(EditSet.Apply([Create(path, "x")], [Missing(path)], Cap));

        Assert.EndsWith(": " + rule, error, StringComparison.Ordinal);
        Assert.StartsWith("Edit #1 (", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".g\u200Cit/config")]
    [InlineData("a/.gi\u200Dt/hooks/x")]
    [InlineData("\uFEFF.GIT/config")]
    [InlineData(".git /config")]
    [InlineData("a/.git. ./config")]
    [InlineData(".git::$INDEX_ALLOCATION/config")]
    [InlineData("sub/Git~1/config")]
    public void PathsThatLookLikeDotGitAreRefused(string path)
    {
        // The text of this error is what the implementer gets back.
        Assert.Equal(
            $"Edit #1 ({path}): the path has a name that some systems read as .git; use another name",
            Error(EditSet.Apply([Create(path, "x")], [Missing(path)], Cap)));
    }

    [Theory]
    [InlineData("docs/\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645.md")]
    [InlineData("\U0001F469\u200D\U0001F4BB/caf\u00E9.txt")]
    [InlineData("a.git/x")]
    [InlineData(".gitignore")]
    [InlineData("git~10")]
    public void OrdinaryNamesWithOtherUnicodeAreAccepted(string path) => Assert.Null(EditPaths.Check(path));

    [Fact]
    public void PathExcludedRejected()
    {
        var error = Error(EditSet.Apply([Modify(".env", "A=1", "A=2")], [new(".env", FileStatus.Excluded, null)], Cap));
        Assert.StartsWith("Edit #1 (.env): the path is excluded", error, StringComparison.Ordinal);

        // A path the plan did not list as a file to change has no state and is refused.
        Assert.Equal(
            "Edit #1 (other.txt): the path is not one of the plan's files to change",
            Error(EditSet.Apply([Create("other.txt", "x")], [Missing("new.txt")], Cap)));
        Assert.Equal(
            "Edit #1 (weird): the path is invalid",
            Error(EditSet.Apply([Create("weird", "x")], [new("weird", FileStatus.Invalid, null)], Cap)));
    }

    [Fact]
    public void PathTooLargeOrBinaryRejected()
    {
        Assert.Equal(
            "Edit #1 (big.json): the file is too large to edit",
            Error(EditSet.Apply([Delete("big.json")], [new("big.json", FileStatus.TooLarge, null)], Cap)));
        Assert.Equal(
            "Edit #2 (logo.png): the file is binary",
            Error(EditSet.Apply(
                [Create("a.txt", "a"), Delete("logo.png")],
                [Missing("a.txt"), new("logo.png", FileStatus.Binary, null)],
                Cap)));
    }

    [Fact]
    public void TotalSizeOverCapRejected()
    {
        var content = new string('x', 60);

        // Exactly at the cap passes; one byte (a multi-byte character counts its UTF-8 bytes) over fails on the edit that crosses it.
        Assert.True(EditSet.Apply([Create("a.txt", content), Create("b.txt", new string('y', 40))], [Missing("a.txt"), Missing("b.txt")], 100).IsValid);
        var error = Error(EditSet.Apply(
            [Create("a.txt", content), Create("b.txt", new string('y', 39) + "é")], [Missing("a.txt"), Missing("b.txt")], 100));
        Assert.Equal("Edit #2 (b.txt): the total edited content exceeds 100 bytes", error);
    }

    [Fact]
    public void TwoEditsSameFileAppliedInOrder()
    {
        var change = Single(EditSet.Apply(
            [Modify("a.txt", "one", "uno"), Modify("a.txt", "uno\ntwo", "uno\ndos")],
            [Present("a.txt", "one\ntwo\nthree\n")],
            Cap));

        Assert.Equal("uno\ndos\nthree\n", change.NewContent);
        Assert.Equal(2, change.EditCount);

        // The second edit sees the first one's result: the original text is gone.
        Assert.Equal(
            "Edit #2 (a.txt): SearchNotFound",
            Error(EditSet.Apply([Modify("a.txt", "one", "uno"), Modify("a.txt", "one", "eins")], [Present("a.txt", "one\n")], Cap)));

        // Create then modify the created file; create then delete it changes nothing.
        Assert.Equal("b\n", Single(EditSet.Apply([Create("n.txt", "a\n"), Modify("n.txt", "a", "b")], [Missing("n.txt")], Cap)).NewContent);
        Assert.Equal(
            "edits: the edits change nothing",
            Error(EditSet.Apply([Create("n.txt", "a\n"), Delete("n.txt")], [Missing("n.txt")], Cap)));
    }

    [Fact]
    public void DiffCrlfPreserved()
    {
        var change = Single(EditSet.Apply([Modify("w.txt", "beta", "BETA")], [Present("w.txt", "alpha\r\nbeta\r\ngamma\r\n")], Cap));
        Assert.Equal("alpha\r\nBETA\r\ngamma\r\n", change.NewContent);
        Assert.Equal(
            "diff --git a/w.txt b/w.txt\n--- a/w.txt\n+++ b/w.txt\n@@ -1,3 +1,3 @@\n alpha\r\n-beta\r\n+BETA\r\n gamma\r\n",
            UnifiedDiffRenderer.Render([change]));

        // A search written with LF matches a CRLF file once more with CRLF, and the replacement keeps CRLF.
        var lf = Single(EditSet.Apply([Modify("w.txt", "alpha\nbeta", "alpha\nbeta\ndelta")], [Present("w.txt", "alpha\r\nbeta\r\ngamma\r\n")], Cap));
        Assert.Equal("alpha\r\nbeta\r\ndelta\r\ngamma\r\n", lf.NewContent);
    }

    [Fact]
    public void DiffNoTrailingNewlineMarker()
    {
        var change = Single(EditSet.Apply([Modify("a.txt", "b", "c")], [Present("a.txt", "a\nb")], Cap));

        Assert.Equal(
            "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1,2 +1,2 @@\n a\n-b\n"
            + "\\ No newline at end of file\n+c\n\\ No newline at end of file\n",
            UnifiedDiffRenderer.Render([change]));

        // Adding the final newline: only the old side carries the marker.
        var added = Single(EditSet.Apply([Modify("a.txt", "b", "b\n")], [Present("a.txt", "a\nb")], Cap));
        Assert.EndsWith("-b\n\\ No newline at end of file\n+b\n", UnifiedDiffRenderer.Render([added]), StringComparison.Ordinal);
    }

    [Fact]
    public void DiffUnicode()
    {
        var change = Single(EditSet.Apply(
            [Modify("i18n.txt", "Grüße", "Grüße, señor 🚀")],
            [Present("i18n.txt", "日本語\nGrüße\nend\n")],
            Cap));

        var diff = UnifiedDiffRenderer.Render([change]);
        Assert.Contains("-Grüße\n+Grüße, señor 🚀\n", diff, StringComparison.Ordinal);
        Assert.Contains(" 日本語\n", diff, StringComparison.Ordinal);
        Assert.Equal((1, 1), UnifiedDiffRenderer.Count(change));
    }

    [Fact]
    public void DiffThreeLinesContextHunkHeaders()
    {
        var original = string.Concat(Enumerable.Range(1, 30).Select(i => $"line {i}\n"));

        var one = Single(EditSet.Apply([Modify("f.txt", "line 10\n", "line ten\n")], [Present("f.txt", original)], Cap));
        Assert.Equal(
            "diff --git a/f.txt b/f.txt\n--- a/f.txt\n+++ b/f.txt\n@@ -7,7 +7,7 @@\n"
            + " line 7\n line 8\n line 9\n-line 10\n+line ten\n line 11\n line 12\n line 13\n",
            UnifiedDiffRenderer.Render([one]));

        // Changes 7 equal lines apart: two hunks; an insertion shifts the second hunk's new start.
        var two = Single(EditSet.Apply(
            [Modify("f.txt", "line 2\n", "line 2\nline 2b\n"), Modify("f.txt", "line 20\n", "line twenty\n")],
            [Present("f.txt", original)],
            Cap));
        var diff = UnifiedDiffRenderer.Render([two]);
        Assert.Contains("@@ -1,5 +1,6 @@\n line 1\n line 2\n+line 2b\n line 3\n line 4\n line 5\n", diff, StringComparison.Ordinal);
        Assert.Contains("@@ -17,7 +18,7 @@\n", diff, StringComparison.Ordinal);

        // Changes at most 6 equal lines apart share one hunk.
        var near = Single(EditSet.Apply(
            [Modify("f.txt", "line 10\n", "X\n"), Modify("f.txt", "line 17\n", "Y\n")],
            [Present("f.txt", original)],
            Cap));
        Assert.Single(UnifiedDiffRenderer.Render([near]).Split("@@ -", StringSplitOptions.None).Skip(1));
        Assert.Contains("@@ -7,14 +7,14 @@\n", UnifiedDiffRenderer.Render([near]), StringComparison.Ordinal);
    }

    [GitAvailableFact]
    public void DiffGitApplyCheckWhenGitAvailable()
    {
        var files = new[]
        {
            Present("README", "Hello World!\n"),
            Present("crlf.txt", "alpha\r\nbeta\r\ngamma\r\n"),
            Present("tail.txt", "a\nb"),
            Present("unicode.txt", "日本語\nGrüße\nend\n"),
            Present("remove.txt", "bye\n"),
            Missing("docs/taskpilot-e2e.md"),
        };
        var result = EditSet.Apply(
            [
                Modify("README", "Hello World!", "Hello TaskPilot!"),
                Modify("crlf.txt", "beta", "BETA"),
                Modify("tail.txt", "b", "c"),
                Modify("unicode.txt", "Grüße", "Grüße 🚀"),
                Delete("remove.txt"),
                Create("docs/taskpilot-e2e.md", "# E2E\n\nCreated by the pipeline.\n"),
            ],
            files,
            Cap);
        Assert.True(result.IsValid, result.Error);
        var patch = UnifiedDiffRenderer.Render(result.Changes);

        var root = Path.Combine(Path.GetTempPath(), "taskpilot-editset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (var file in files.Where(f => f.Status == FileStatus.Present))
            {
                var path = Path.Combine(root, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(file.Content!));
            }

            var patchPath = Path.Combine(root, "change.diff");
            File.WriteAllBytes(patchPath, new UTF8Encoding(false).GetBytes(patch));

            Git(root, "init", "-q");
            Git(root, "-c", "core.autocrlf=false", "apply", "--check", "change.diff");
            Git(root, "-c", "core.autocrlf=false", "apply", "change.diff");

            foreach (var change in result.Changes)
            {
                var path = Path.Combine(root, change.Path);
                if (change.NewContent is null)
                {
                    Assert.False(File.Exists(path), change.Path);
                }
                else
                {
                    Assert.Equal(change.NewContent, Encoding.UTF8.GetString(File.ReadAllBytes(path)));
                }
            }
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static void Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo(GitAvailableFactAttribute.GitPath!)
        {
            WorkingDirectory = directory,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        _ = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {error}");
    }
}

/// <summary>
/// Runs the test only when a <c>git</c> binary is on the PATH (test code only: production code never calls Git, ADR 0009, C29);
/// otherwise the test is skipped with the reason.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class GitAvailableFactAttribute : FactAttribute
{
    public GitAvailableFactAttribute()
    {
        if (GitPath is null)
        {
            Skip = "No git binary on the PATH: the git apply --check compatibility test needs one.";
        }
    }

    public static string? GitPath { get; } = Find();

    private static string? Find()
    {
        var names = OperatingSystem.IsWindows() ? new[] { "git.exe", "git.cmd" } : ["git"];
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(directory => names.Select(name => Path.Combine(directory.Trim('"'), name)))
            .FirstOrDefault(File.Exists);
    }
}
