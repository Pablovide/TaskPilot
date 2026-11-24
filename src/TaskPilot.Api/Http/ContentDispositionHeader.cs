using System.Text;

namespace TaskPilot.Api.Http;

/// <summary>
/// Builds the <c>Content-Disposition</c> of an attachment download (A5, ADR 0090): always <c>attachment</c>, with a safe ASCII
/// <c>filename</c> fallback and the real name percent-encoded in <c>filename*</c> (RFC 6266, RFC 5987). The raw name is never
/// concatenated into the header: quotes, backslashes, semicolons, control characters, CR/LF and path parts cannot break out of it.
/// </summary>
public static class ContentDispositionHeader
{
    public const string FallbackName = "download";

    public static string Attachment(string? fileName)
    {
        var name = string.IsNullOrWhiteSpace(fileName) ? FallbackName : fileName;

        // Built by hand on purpose: ContentDispositionHeaderValue.FileNameStar would percent-encode an already encoded value again.
        // Both parts are escaped by construction: the fallback holds only printable ASCII without quote, backslash, semicolon or
        // percent; the extended value holds only attr-chars and %XX.
        return $"attachment; filename=\"{AsciiFallback(name)}\"; filename*=UTF-8''{Encode(name)}";
    }

    /// <summary>The path part removed, every character outside printable ASCII and every header-significant one replaced by <c>_</c>.</summary>
    public static string AsciiFallback(string fileName)
    {
        var leaf = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        var builder = new StringBuilder(leaf.Length);
        foreach (var c in leaf)
        {
            builder.Append(c is >= ' ' and <= '~' and not '"' and not '\\' and not ';' and not '%' ? c : '_');
        }

        var fallback = builder.ToString().Trim();
        return fallback.Length == 0 ? FallbackName : fallback;
    }

    // RFC 5987 attr-char: ALPHA / DIGIT / "!" / "#" / "$" / "&" / "+" / "-" / "." / "^" / "_" / "`" / "|" / "~"; the rest is %XX of the UTF-8 bytes.
    private static string Encode(string fileName)
    {
        var leaf = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        var builder = new StringBuilder(leaf.Length * 3);
        foreach (var b in Encoding.UTF8.GetBytes(leaf))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || "!#$&+-.^_`|~".Contains(c)))
            {
                builder.Append(c);
            }
            else
            {
                builder.Append('%').Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}
