using System.Buffers;
using System.Buffers.Text;
using System.Text;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// Reads the first answer of the smart HTTP protocol: a <c># service=...</c> pkt-line, a flush packet, then one pkt-line
/// <c>id ref</c> for each ref (capabilities after a NUL on the first one) and a flush packet. The text comes from the remote.
/// </summary>
internal static class GitAdvertisement
{
    /// <summary>Enough for the service line and the longest first ref line, which has the capabilities.</summary>
    public const int HeadLength = 66_000;

    private const int LengthDigits = 4;
    private const int IdLength = 40;

    private static readonly SearchValues<byte> HexDigits = SearchValues.Create("0123456789abcdefABCDEF"u8);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>False for an answer that is no advertisement of <paramref name="service"/>, or is cut off before its end.</summary>
    public static bool IsValid(ReadOnlySpan<byte> answer, string service)
    {
        if (!TryReadService(ref answer, service))
        {
            return false;
        }

        while (TryReadLine(ref answer, out var line, out var flush))
        {
            if (flush)
            {
                // libgit2 would read on and fail on what follows.
                return answer.IsEmpty;
            }

            if (!IsShallow(line) && !IsRef(line))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// The branch that HEAD of the remote names, from the <c>symref=HEAD:</c> capability; null when the remote does not say it (an
    /// empty or detached HEAD, an old server) or when the domain refuses the name. Never a guess from equal commit ids.
    /// </summary>
    /// <param name="answer">The start of an upload-pack advertisement, at least <see cref="HeadLength"/> bytes or all of it.</param>
    public static BranchName? DefaultBranch(ReadOnlySpan<byte> answer)
    {
        if (!TryReadService(ref answer, "git-upload-pack")
            || !TryReadLine(ref answer, out var line, out _)
            || line.IndexOf((byte)0) is not (>= 0 and var end))
        {
            return null;
        }

        var capabilities = line[(end + 1)..].TrimEnd((byte)'\n');
        var prefix = "symref=HEAD:refs/heads/"u8;
        foreach (var range in capabilities.Split((byte)' '))
        {
            var capability = capabilities[range];
            if (!capability.StartsWith(prefix))
            {
                continue;
            }

            try
            {
                return BranchName.Create(StrictUtf8.GetString(capability[prefix.Length..])) is { IsSuccess: true } name ? name.Value : null;
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }

        return null;
    }

    private static bool TryReadService(ref ReadOnlySpan<byte> rest, string service) =>
        TryReadLine(ref rest, out var line, out var flush)
        && !flush
        && line.TrimEnd((byte)'\n').SequenceEqual(Encoding.ASCII.GetBytes("# service=" + service))
        && TryReadLine(ref rest, out _, out flush)
        && flush;

    private static bool IsShallow(ReadOnlySpan<byte> line)
    {
        var prefix = "shallow "u8;
        return line.StartsWith(prefix)
            && line[prefix.Length..].TrimEnd((byte)'\n') is { Length: IdLength } id
            && !id.ContainsAnyExcept(HexDigits);
    }

    private static bool IsRef(ReadOnlySpan<byte> line) =>
        line.Length > IdLength + 1 && line[IdLength] == (byte)' ' && !line[..IdLength].ContainsAnyExcept(HexDigits);

    private static bool TryReadLine(ref ReadOnlySpan<byte> rest, out ReadOnlySpan<byte> line, out bool flush)
    {
        line = default;
        flush = false;
        if (rest.Length < LengthDigits
            || !Utf8Parser.TryParse(rest[..LengthDigits], out int length, out var digits, 'x')
            || digits != LengthDigits
            || (length != 0 && length < LengthDigits)
            || length > rest.Length)
        {
            return false;
        }

        flush = length == 0;
        line = flush ? default : rest[LengthDigits..length];
        rest = rest[(flush ? LengthDigits : length)..];
        return true;
    }
}
