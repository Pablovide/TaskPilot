using Microsoft.Extensions.Options;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Storage;

namespace TaskPilot.Infrastructure.Attachments;

/// <summary>
/// Attachment content on the local file system under a configured root (ADR 0087). Keys are
/// <c>{projectId}/{taskId}/{attachmentId}</c> only; any other shape is refused before a path is built, and the resolved path
/// is checked to be inside the root as a second barrier.
/// </summary>
public sealed class LocalFileAttachmentStorage : IAttachmentStorage
{
    private const int BufferSize = 81920;

    private readonly string _root;

    public LocalFileAttachmentStorage(IOptions<AttachmentOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _root = options.Value.ResolveRootPath();
    }

    public async Task<StoredAttachment> SaveAsync(
        ProjectId projectId,
        TaskItemId taskId,
        AttachmentId attachmentId,
        Stream content,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        var key = AttachmentStorageKey.Create(projectId, taskId, attachmentId);
        var path = ResolvePath(key);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);

        // The temp file lives in the same directory so the final move is a rename on one volume: no half file under the key.
        var temp = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        long written = 0;
        try
        {
            await using (var target = new FileStream(
                temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    written += read;
                    if (written > maxBytes)
                    {
                        throw new AttachmentSizeLimitExceededException();
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        return new StoredAttachment(key, written);
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(storageKey);
        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        try
        {
            Stream stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Task.FromResult<Stream?>(stream);
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
        catch (DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        // File.Delete ignores a missing file but throws when the directory is missing: both mean "already gone".
        try
        {
            File.Delete(ResolvePath(storageKey));
        }
        catch (DirectoryNotFoundException)
        {
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoredAttachmentKey>> ListKeysAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_root)) return Task.FromResult<IReadOnlyList<StoredAttachmentKey>>([]);
        var keys = new List<StoredAttachmentKey>();
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = Path.GetRelativePath(_root, file).Replace(Path.DirectorySeparatorChar, '/');
            if (AttachmentStorageKey.IsValid(key))
                keys.Add(new StoredAttachmentKey(key, File.GetLastWriteTimeUtc(file)));
        }
        return Task.FromResult<IReadOnlyList<StoredAttachmentKey>>(keys);
    }

    private string ResolvePath(string storageKey)
    {
        if (!AttachmentStorageKey.IsValid(storageKey))
        {
            throw new ArgumentException("The storage key is not a valid attachment key.", nameof(storageKey));
        }

        var path = Path.GetFullPath(Path.Combine(_root, storageKey));
        var rootWithSeparator = Path.TrimEndingDirectorySeparator(_root) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootWithSeparator, StringComparison.Ordinal))
        {
            throw new ArgumentException("The storage key resolves outside the storage root.", nameof(storageKey));
        }

        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: a leftover temp file is never served (it is not a valid key).
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
