using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TaskPilot.Api.Http;

/// <summary>
/// The one <c>InvalidModelStateResponseFactory</c> (K11, A1): framework model-binding and validation failures answer the
/// contract's 400 <c>Validation.Failed</c> problem (<c>code</c>, <c>errors</c>, <c>traceId</c>, <c>application/problem+json</c>).
/// </summary>
public static class ValidationProblemFactory
{
    private const string BodyKey = "body";

    private const string Fallback = "The value is not valid.";

    public static IActionResult Create(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var errors = new Dictionary<string, string[]>();
        foreach (var (key, entry) in context.ModelState)
        {
            if (entry.ValidationState != ModelValidationState.Invalid)
            {
                continue;
            }

            // DECISION: a missing ErrorMessage means the framework only has an exception (malformed JSON, a type mismatch);
            // its text can name internal types and paths, so the client gets a generic message instead.
            var messages = entry.Errors
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? Fallback : e.ErrorMessage)
                .Distinct()
                .ToArray();
            var field = FieldName(key);
            errors[field] = errors.TryGetValue(field, out var existing) ? [.. existing, .. messages] : messages;
        }

        if (errors.Count == 0)
        {
            errors[BodyKey] = [Fallback];
        }

        var problem = ProblemResponses.Create(
            context.HttpContext, StatusCodes.Status400BadRequest, ProblemResponses.ValidationCode, "Validation failed", errors);
        return new ProblemObjectResult(problem);
    }

    /// <summary>"Title" and "$.title" become "title"; "Items[0].Name" becomes "items[0].name"; the root key becomes "body".</summary>
    public static string FieldName(string key)
    {
        // The header binder reports the header name; the contract uses the camelCase parameter name (xRequestedWith).
        if (key == RequestedWithHeader.Name)
        {
            return "xRequestedWith";
        }

        var path = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key == "$" ? string.Empty : key;
        if (path.Length == 0)
        {
            return BodyKey;
        }

        return string.Join('.', path.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
    }
}
