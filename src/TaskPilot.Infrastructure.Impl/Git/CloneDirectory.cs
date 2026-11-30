namespace TaskPilot.Infrastructure.Git;

/// <summary>File system helpers of the clone store.</summary>
internal static class CloneDirectory
{
    /// <summary>
    /// Deletes a clone folder, or does nothing when there is none (3.5b C5). libgit2 writes object and pack files read-only,
    /// which Windows refuses to delete, so the attribute is cleared first. A link inside the folder is removed, never followed.
    /// </summary>
    public static void Delete(string path)
    {
        var directory = new DirectoryInfo(path);
        if (directory.Exists)
        {
            Delete(directory);
        }
    }

    /// <summary>The bytes of every file under <paramref name="path"/>.</summary>
    public static long Measure(string path) =>
        new DirectoryInfo(path)
            .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Sum(file => file.Length);

    private static void Delete(DirectoryInfo directory)
    {
        if (!directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                if (entry is DirectoryInfo child)
                {
                    Delete(child);
                }
                else
                {
                    // A file link is deleted as it is: changing its attributes would change its target's.
                    if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        entry.Attributes = FileAttributes.Normal;
                    }

                    entry.Delete();
                }
            }
        }

        directory.Delete();
    }
}
