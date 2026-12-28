using System.Diagnostics;
using System.Text;
using LibGit2Sharp;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>
/// A bare repository of <see cref="GitHttpServer"/>. Commits are written straight to its object database; the <c>git</c> binary
/// of the PATH answers the questions, isolated from the configuration and the credentials of the machine.
/// </summary>
internal sealed class GitServerRepository : IDisposable
{
    public const string MainBranch = "refs/heads/main";

    private readonly TempFolder folder = new();
    private DateTimeOffset when = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public GitServerRepository()
    {
        File.WriteAllText(System.IO.Path.Combine(folder.Path, "empty.gitconfig"), string.Empty);
        Directory.CreateDirectory(Path);
        Git("init", "--quiet", "--bare", "--initial-branch=main", ".");
        Configure("http.receivepack", "true");
        // No work left in the background when a test deletes the folder.
        Configure("receive.autogc", "false");
        Configure("gc.auto", "0");
    }

    /// <summary>The folder that <c>git http-backend</c> serves; the repository is <see cref="Name"/> in it.</summary>
    public string Root => folder.Path;

    public const string Name = "repo.git";

    public string Path => System.IO.Path.Combine(folder.Path, Name);

    public void Configure(string key, string value) => Git("config", key, value);

    /// <summary>Adds a commit to a branch, keeping the files of its parent; the branch is created when it is missing.</summary>
    /// <param name="parent">The parent instead of the branch's tip: moves the branch, also backwards.</param>
    public string Commit(string reference, string file, byte[] content, string? parent = null) => Commit(
        reference,
        (repository, tree) => tree.Add(
            file, repository.ObjectDatabase.CreateBlob(new MemoryStream(content)), Mode.NonExecutableFile),
        parent);

    /// <summary>Adds a commit whose tree <paramref name="change"/> edits: for modes, links and submodules.</summary>
    public string Commit(string reference, Action<Repository, TreeDefinition> change, string? parent = null)
    {
        using var repository = new Repository(Path);
        var tip = parent is not null ? repository.Lookup<Commit>(parent) : repository.Refs[reference]?.ResolveToDirectReference().Target as Commit;
        var tree = tip is null ? new TreeDefinition() : TreeDefinition.From(tip);
        change(repository, tree);
        when = when.AddMinutes(1);
        var author = new Signature("Test", "test@example.invalid", when);
        var commit = repository.ObjectDatabase.CreateCommit(
            author, author, "Change\n", repository.ObjectDatabase.CreateTree(tree), tip is null ? [] : [tip], prettifyMessage: false);
        repository.Refs.Add(reference, commit.Id, allowOverwrite: true);
        return commit.Sha;
    }

    public string Commit(string reference, string file, string content, string? parent = null) =>
        Commit(reference, file, Encoding.UTF8.GetBytes(content), parent);

    /// <summary>The commit of a ref, or null.</summary>
    public string? Head(string reference)
    {
        var (exit, output) = TryGit("rev-parse", "--verify", "--quiet", reference);
        return exit == 0 ? output.Trim() : null;
    }

    /// <summary>Refuses every update of a ref with this text, as the protected branch rules of a host do.</summary>
    public void Protect(string reference, string message)
    {
        var hook = System.IO.Path.Combine(Path, "hooks", "update");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, $"#!/bin/sh\nif [ \"$1\" = \"{reference}\" ]; then echo \"{message}\" >&2; exit 1; fi\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    public string Git(params string[] arguments)
    {
        var (exit, output) = TryGit(arguments);
        return exit == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} ({exit}): {output}");
    }

    /// <summary>Standard output and standard error together, and the exit code.</summary>
    public (int Exit, string Output) TryGit(params string[] arguments)
    {
        using var process = Process.Start(StartInfo(arguments))!;
        process.StandardInput.Close();
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.GetAwaiter().GetResult());
    }

    /// <summary>A <c>git</c> process in this repository that reads nothing of the machine's configuration.</summary>
    public ProcessStartInfo StartInfo(params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = Path,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var inherited in start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(inherited);
        }

        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = System.IO.Path.Combine(folder.Path, "empty.gitconfig");
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["HOME"] = folder.Path;
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    public void Dispose() => folder.Dispose();
}
