using System.Collections.Frozen;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>
/// The one list of what never enters a repository context (3.5b G7, ADR 0109): vendored and generated content, binaries, large
/// files and files whose name says they hold secrets. Paths are repository-relative with '/' separators. Every name rule ignores
/// case, so <c>Node_Modules</c> or <c>Secrets.PEM</c> do not slip through.
/// </summary>
// DECISION (3.5b, ADR 0109): excluded entries are left out of the tree too, so one rule decides what a context may mention.
// Rejected: listing them in the tree, which spends budget on node_modules and tells the model which secret files exist.
internal static class RepositoryExclusions
{
    public const int MaxFileSizeBytes = 1024 * 1024;

    /// <summary>How much of a file is searched for a NUL byte to call it binary.</summary>
    public const int BinaryProbeBytes = 8 * 1024;

    private static readonly FrozenSet<string> ExcludedDirectories = Names(
        "node_modules", "bin", "obj", "dist", "build", ".git", "vendor",
        // Folders that hold credentials of cloud, container and ssh tools (review 1 R1-08).
        ".aws", ".docker", ".kube", ".ssh", ".gnupg");

    // DECISION (3.5b): the contract's list ends in "...", so the lock files of other common package managers are included.
    private static readonly FrozenSet<string> LockFiles = Names(
        "package-lock.json", "npm-shrinkwrap.json", "yarn.lock", "pnpm-lock.yaml", "bun.lock", "bun.lockb",
        "packages.lock.json", "Cargo.lock", "poetry.lock", "Pipfile.lock", "uv.lock", "Gemfile.lock", "composer.lock",
        "go.sum", "Podfile.lock", "Package.resolved", "pubspec.lock", "mix.lock", "flake.lock", "gradle.lockfile",
        ".terraform.lock.hcl");

    // DECISION (3.5b, ADR 0109): beyond the contract's patterns, other files that conventionally hold credentials are excluded
    // too (package manager and netrc credentials, the other default ssh key names, secrets.json, Terraform state). Excluding too
    // much only costs context; including a credential sends it to a model provider.
    private static readonly FrozenSet<string> SecretFiles = Names(
        ".npmrc", ".netrc", "_netrc", ".pypirc", ".git-credentials", ".htpasswd", ".pgpass", "kubeconfig",
        "credentials", "credentials.json");

    // "<prefix>*.json": downloaded OAuth clients and cloud service account keys.
    private static readonly string[] SecretJsonPrefixes = ["client_secret", "service-account"];

    private static readonly FrozenSet<string> SecretExtensions = Names(
        ".pem", ".key", ".pfx", ".p12", ".jks", ".keystore", ".ppk", ".env", ".tfstate", ".tfvars");

    private static readonly string[] SecretPrefixes = [".env", "id_rsa", "id_dsa", "id_ecdsa", "id_ed25519"];

    private static readonly FrozenSet<string> BinaryExtensions = Names(
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".webp", ".avif", ".tif", ".tiff", ".heic", ".psd",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp",
        ".zip", ".gz", ".tgz", ".tar", ".bz2", ".xz", ".zst", ".7z", ".rar", ".jar", ".war", ".ear", ".nupkg", ".snupkg", ".whl",
        ".exe", ".dll", ".so", ".dylib", ".a", ".lib", ".o", ".obj", ".pdb", ".class", ".pyc", ".wasm", ".node",
        ".bin", ".dat", ".db", ".sqlite", ".mdf", ".ldf", ".parquet", ".iso", ".dmg", ".img",
        ".mp3", ".mp4", ".m4a", ".wav", ".flac", ".ogg", ".avi", ".mov", ".mkv", ".webm",
        ".woff", ".woff2", ".ttf", ".otf", ".eot", ".snk");

    /// <summary>True when nothing under a directory with this name (one segment) is ever read or listed.</summary>
    public static bool IsExcludedDirectory(string name) =>
        ExcludedDirectories.Contains(name)
        // A ".env" or ".envs" folder holds the same kind of values as a ".env" file.
        || name.StartsWith(".env", StringComparison.OrdinalIgnoreCase);

    /// <summary>The rules a file name (the last segment) decides alone, without reading anything.</summary>
    public static bool IsExcludedFileName(string name)
    {
        var extension = Path.GetExtension(name);
        return LockFiles.Contains(name)
            || SecretFiles.Contains(name)
            || SecretExtensions.Contains(extension)
            || BinaryExtensions.Contains(extension)
            || SecretPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            // "secrets.*": it also leaves out a source file of that name, which only costs context.
            || name.StartsWith("secrets.", StringComparison.OrdinalIgnoreCase)
            || (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && SecretJsonPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            || name.Contains(".min.", StringComparison.OrdinalIgnoreCase)
            || name.Contains(".secrets.", StringComparison.OrdinalIgnoreCase)
            || (name.StartsWith("appsettings.Production", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The path rules applied to every segment of a file path.</summary>
    public static bool IsExcludedPath(string path)
    {
        var segments = path.Split('/');
        return segments[..^1].Any(IsExcludedDirectory) || IsExcludedFileName(segments[^1]);
    }

    public static bool IsTooLarge(long sizeBytes) => sizeBytes > MaxFileSizeBytes;

    /// <summary>True when the first <see cref="BinaryProbeBytes"/> hold a NUL byte.</summary>
    public static bool LooksBinary(ReadOnlySpan<byte> start) =>
        start[..Math.Min(start.Length, BinaryProbeBytes)].Contains((byte)0);

    private static FrozenSet<string> Names(params string[] names) => names.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
