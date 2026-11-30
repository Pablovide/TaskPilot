using System.Text;
using LibGit2Sharp;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Context;

/// <summary>
/// A bare repository in a temp folder, shaped like a clone of the store: its branches are <c>refs/remotes/origin/*</c>. Commits
/// are written straight to the object database with a fixed author and time, so equal content gives equal shas.
/// </summary>
internal sealed class BareRepositoryFixture : IDisposable
{
    private static readonly Signature Author = new("Test", "test@example.invalid", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    private readonly Repository _repository;

    public BareRepositoryFixture()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "taskpilot-context-tests", Guid.NewGuid().ToString("N"));
        Repository.Init(Path, isBare: true);
        _repository = new Repository(Path);
    }

    public string Path { get; }

    public static (string Path, byte[] Content) File(string path, string content) => (path, Encoding.UTF8.GetBytes(content));

    public string Commit(string branch, params (string Path, string Content)[] files) =>
        Commit(branch, files.Select(file => File(file.Path, file.Content)).ToArray());

    public string Commit(string branch, params (string Path, byte[] Content)[] files)
    {
        var tree = new TreeDefinition();
        foreach (var (path, content) in files)
        {
            tree.Add(path, CreateBlob(content), Mode.NonExecutableFile);
        }

        return Commit(branch, tree);
    }

    public Blob CreateBlob(byte[] content)
    {
        using var stream = new MemoryStream(content);
        return _repository.ObjectDatabase.CreateBlob(stream);
    }

    public Blob CreateBlob(string content) => CreateBlob(Encoding.UTF8.GetBytes(content));

    public string Commit(string branch, TreeDefinition tree) =>
        Commit(branch, _repository.ObjectDatabase.CreateTree(tree));

    public Tree CreateTree(TreeDefinition tree) => _repository.ObjectDatabase.CreateTree(tree);

    private string Commit(string branch, Tree tree)
    {
        var commit = _repository.ObjectDatabase.CreateCommit(Author, Author, "test", tree, [], prettifyMessage: false);
        _repository.Refs.Add("refs/remotes/origin/" + branch, commit.Id, allowOverwrite: true);
        return commit.Sha;
    }

    public void Dispose()
    {
        _repository.Dispose();
        if (!Directory.Exists(Path))
        {
            return;
        }

        // libgit2 writes objects read-only, which stops a delete on Windows (3.5b C5).
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
            System.IO.File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Path, recursive: true);
    }
}
