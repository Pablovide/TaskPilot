using System.Buffers.Text;
using System.Text;

namespace TaskPilot.Infrastructure.Git.Push;

/// <summary>
/// Reads the command list of a receive-pack request: pkt-lines <c>old-id new-id ref</c> (capabilities after a NUL on the first
/// one), a flush packet, then the pack.
/// </summary>
internal static class ReceivePackRequest
{
    private const int LengthDigits = 4;
    private const string MissingId = "0000000000000000000000000000000000000000";

    /// <summary>
    /// True when the request is one command, the one of <paramref name="target"/>, followed by a pack. Compared as a whole
    /// and not field by field, so a second command, a delete, another ref, a shallow line or push options do not match.
    /// </summary>
    public static bool IsAllowed(ReadOnlySpan<byte> request, GitPushTarget target)
    {
        if (request.Length < LengthDigits
            || !Utf8Parser.TryParse(request[..LengthDigits], out int length, out var digits, 'x')
            || digits != LengthDigits
            || length <= LengthDigits
            || length > request.Length)
        {
            return false;
        }

        var command = request[LengthDigits..length];
        var capabilities = command.IndexOf((byte)0);
        if (capabilities >= 0)
        {
            command = command[..capabilities];
        }

        return request[length..].StartsWith("0000PACK"u8)
            && (Matches(command, MissingId, target) || Matches(command, target.BaseCommit, target));
    }

    private static bool Matches(ReadOnlySpan<byte> command, string oldId, GitPushTarget target) =>
        target.NewCommit != MissingId
        && command.SequenceEqual(Encoding.UTF8.GetBytes($"{oldId} {target.NewCommit} {target.Reference}"));
}
