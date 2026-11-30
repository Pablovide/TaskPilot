using System.Text;
using LibGit2Sharp;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

/// <summary>3.5b review 1 R1-01: whoever pushes a branch chooses its commit date, which may be one .NET cannot represent.</summary>
public sealed class RepositoryCloneStoreCommitDateTests : IDisposable
{
    private readonly CloneStoreHarness harness = new();
    private readonly SourceRepository source = SourceRepository.WithBranches();

    public void Dispose()
    {
        source.Dispose();
        harness.Dispose();
    }

    /// <summary>Writes the commit object itself: the library's signature type cannot hold such a date.</summary>
    private string AddBranchWithCommitter(string branch, string timeAndOffset)
    {
        using var repository = source.Open();
        var tip = repository.Branches["main"].Tip;
        var text = $"tree {tip.Tree.Sha}\nparent {tip.Sha}\n"
            + "author Test <test@example.invalid> 1767268800 +0000\n"
            + $"committer Test <test@example.invalid> {timeAndOffset}\n\nodd date\n";
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var id = repository.ObjectDatabase.Write<Commit>(content, content.Length);
        repository.Refs.Add("refs/heads/" + branch, id);
        return id.Sha;
    }

    [Theory]
    // The date of gitlab-test's "spooky-stuff" branch.
    [InlineData("9223372036854775 +0000")]
    [InlineData("253402300800 +0000")]
    public async Task ABranchWithAnUnreadableDateIsListedAtTheEpochAndDoesNotFailTheSync(string timeAndOffset)
    {
        var sha = AddBranchWithCommitter("spooky", timeAndOffset);

        var result = await harness.Store().SyncFromAsync(harness.Target(), source.Path, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var spooky = Assert.Single(result.Value.Branches, b => b.Name.Value == "spooky");
        Assert.Equal(sha, spooky.HeadCommit.Value);
        Assert.Equal(DateTimeOffset.UnixEpoch, spooky.LastCommitAt);
        Assert.Equal(4, result.Value.Branches.Count);
    }

    // libgit2 itself replaces an offset it finds invalid, so the date stays readable; .NET never sees the typed offset.
    [Theory]
    [InlineData("1767268800 +9900")]
    [InlineData("1767268800 +1500")]
    public async Task ABranchWithAnOutOfRangeOffsetDoesNotFailTheSync(string timeAndOffset)
    {
        AddBranchWithCommitter("spooky", timeAndOffset);

        var result = await harness.Store().SyncFromAsync(harness.Target(), source.Path, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var spooky = Assert.Single(result.Value.Branches, b => b.Name.Value == "spooky");
        Assert.Equal(1767268800, spooky.LastCommitAt.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task ADefaultBranchWithSuchADateStillSyncs()
    {
        var sha = AddBranchWithCommitter("spooky", "9223372036854775 +0000");

        var result = await harness.Store().SyncFromAsync(harness.Target(branch: "spooky"), source.Path, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(sha, result.Value.HeadCommit.Value);
    }
}
