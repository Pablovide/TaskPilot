using Microsoft.Extensions.Options;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Infrastructure.Attachments;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class LocalFileAttachmentStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "taskpilot-storage-tests", Guid.NewGuid().ToString("N"));
    private readonly LocalFileAttachmentStorage _storage;

    public LocalFileAttachmentStorageTests()
    {
        _storage = new LocalFileAttachmentStorage(Options.Create(new AttachmentOptions { RootPath = _root }));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static MemoryStream Bytes(int length) => new(Enumerable.Range(0, length).Select(i => (byte)(i % 251)).ToArray());

    private Task<StoredAttachment> SaveAsync(ProjectId p, TaskItemId t, AttachmentId a, Stream content, long max = 1024) =>
        _storage.SaveAsync(p, t, a, content, max);

    [Fact]
    public async Task SaveThenReadReturnsTheSameBytesUnderTheIdKey()
    {
        var (p, t, a) = (ProjectId.New(), TaskItemId.New(), AttachmentId.New());

        var stored = await SaveAsync(p, t, a, Bytes(500));

        Assert.Equal($"{p.Value:D}/{t.Value:D}/{a.Value:D}", stored.StorageKey);
        Assert.Equal(500, stored.BytesWritten);
        Assert.True(AttachmentStorageKey.IsValid(stored.StorageKey));
        await using var read = await _storage.OpenReadAsync(stored.StorageKey);
        Assert.NotNull(read);
        using var copy = new MemoryStream();
        await read.CopyToAsync(copy);
        Assert.Equal(Bytes(500).ToArray(), copy.ToArray());
    }

    [Fact]
    public async Task ExactlyTheMaximumIsAccepted()
    {
        var stored = await SaveAsync(ProjectId.New(), TaskItemId.New(), AttachmentId.New(), Bytes(1024), 1024);

        Assert.Equal(1024, stored.BytesWritten);
    }

    [Fact]
    public async Task OneByteOverTheMaximumThrowsAndLeavesNothingBehind()
    {
        var (p, t, a) = (ProjectId.New(), TaskItemId.New(), AttachmentId.New());

        await Assert.ThrowsAsync<AttachmentSizeLimitExceededException>(() => SaveAsync(p, t, a, Bytes(1025), 1024));

        Assert.Null(await _storage.OpenReadAsync(AttachmentStorageKey.Create(p, t, a)));
        var directory = Path.Combine(_root, p.Value.ToString("D"), t.Value.ToString("D"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
    }

    [Fact]
    public async Task EmptyContentIsStoredAsZeroBytes()
    {
        var stored = await SaveAsync(ProjectId.New(), TaskItemId.New(), AttachmentId.New(), new MemoryStream());

        Assert.Equal(0, stored.BytesWritten);
    }

    [Fact]
    public async Task MissingKeyReadsAsNull()
    {
        var key = AttachmentStorageKey.Create(ProjectId.New(), TaskItemId.New(), AttachmentId.New());

        Assert.Null(await _storage.OpenReadAsync(key));
    }

    [Fact]
    public async Task DeleteRemovesTheContentAndDeletingTwiceIsFine()
    {
        var stored = await SaveAsync(ProjectId.New(), TaskItemId.New(), AttachmentId.New(), Bytes(10));

        await _storage.DeleteAsync(stored.StorageKey);
        await _storage.DeleteAsync(stored.StorageKey);

        Assert.Null(await _storage.OpenReadAsync(stored.StorageKey));
    }

    [Fact]
    public async Task DeleteOfAKeyThatNeverExistedIsFine()
    {
        await _storage.DeleteAsync(AttachmentStorageKey.Create(ProjectId.New(), TaskItemId.New(), AttachmentId.New()));
    }

    [Fact]
    public async Task SavingTwiceUnderTheSameKeyReplacesTheContent()
    {
        var (p, t, a) = (ProjectId.New(), TaskItemId.New(), AttachmentId.New());
        await SaveAsync(p, t, a, Bytes(10));

        var stored = await SaveAsync(p, t, a, Bytes(20));

        await using var read = await _storage.OpenReadAsync(stored.StorageKey);
        Assert.Equal(20, read!.Length);
    }

    public static TheoryData<string> BadKeys() => new()
    {
        string.Empty,
        "..",
        "../../etc/passwd",
        "/etc/passwd",
        "C:/Windows/win.ini",
        "a/b/c",
        "11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111",
        "11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/x",
        "11111111-1111-1111-1111-111111111111/../11111111-1111-1111-1111-111111111111",
        "11111111-1111-1111-1111-111111111111\\11111111-1111-1111-1111-111111111111\\11111111-1111-1111-1111-111111111111",
        "11111111-1111-1111-1111-111111111111//11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111",
        "/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111",
        "11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/",
        "11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111\n",
        "AAAAAAAA-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111",
        "{11111111-1111-1111-1111-111111111111}/11111111-1111-1111-1111-111111111111/11111111-1111-1111-1111-111111111111",
    };

    [Theory]
    [MemberData(nameof(BadKeys))]
    public async Task MalformedAndTraversalKeysAreRefusedByEveryOperation(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.OpenReadAsync(key));
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.DeleteAsync(key));
        Assert.False(AttachmentStorageKey.IsValid(key));
    }

    [Fact]
    public void NullKeyIsNotValid()
    {
        Assert.False(AttachmentStorageKey.IsValid(null));
    }

    [Fact]
    public void OptionsDefaultToTenMebibytesAndATempFolderRoot()
    {
        var options = new AttachmentOptions();

        Assert.Equal(10_485_760, options.MaxSizeBytes);
        Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), options.ResolveRootPath(), StringComparison.Ordinal);
    }
}
