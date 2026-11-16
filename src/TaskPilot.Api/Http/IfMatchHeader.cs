using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Http;

/// <summary>
/// Reads the <c>If-Match</c> precondition of the task writes (ADR 0039, ADR 0070, conventions 2, A1/A2). Bind the header
/// as <c>[FromHeader(Name = IfMatchHeader.Name)] string? ifMatch</c> (nullable, so MVC does not answer its own 400 when it is
/// missing) and call <see cref="TryParse"/>; the OpenAPI transformer in Program.cs still publishes the parameter as required.
/// </summary>
public static partial class IfMatchHeader
{
    public const string Name = "If-Match";

    private static readonly DomainError Malformed = new(
        ProblemResponses.ValidationCode,
        "If-Match must be exactly one strong entity tag with the version, for example \"7\".",
        ErrorType.Validation);

    /// <summary>
    /// Missing or blank: <see cref="ConcurrencyErrors.PreconditionRequired"/> (428). Not exactly one quoted decimal
    /// <c>long</c> (weak tag, list, <c>*</c>, unquoted, signed, overflow): a <c>Validation.Failed</c> error (400).
    /// </summary>
    // DECISION (A2): "*" is rejected as malformed. The task writes need the exact version to make the UPDATE conditional;
    // "*" would mean "any version" and silently turn the write into a last-writer-wins overwrite.
    public static Result<long> Parse(string? headerValue)
    {
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return Result.Failure<long>(ConcurrencyErrors.PreconditionRequired);
        }

        var match = StrongTag().Match(headerValue.Trim());
        return match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? Result.Success(version)
            : Result.Failure<long>(Malformed);
    }

    /// <summary>
    /// Call shape for controllers:
    /// <code>
    /// if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem)) return problem;
    /// </code>
    /// </summary>
    public static bool TryParse(string? headerValue, HttpContext http, out long version, out IActionResult problem)
    {
        var result = Parse(headerValue);
        if (result.IsSuccess)
        {
            version = result.Value;
            problem = null!;
            return true;
        }

        version = 0;
        problem = result.Error.ToProblem(http, Name);
        return false;
    }

    /// <summary>The <c>ETag</c> text for a version, the same form <see cref="Parse"/> accepts.</summary>
    public static string Format(long version) => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    [GeneratedRegex("^\"([0-9]+)\"$", RegexOptions.CultureInvariant)]
    private static partial Regex StrongTag();
}
