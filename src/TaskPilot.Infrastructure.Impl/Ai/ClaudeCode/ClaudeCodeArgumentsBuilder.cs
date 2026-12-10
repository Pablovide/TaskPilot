using System.Globalization;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>The command line of one call (C3, ADR 0148). Pure. It takes no credential, so none can end up in an argument.</summary>
// DECISION: MaxOutputTokens and Temperature have no CLI flag, so neither is enforced by the CLI; the run's budget check still uses
// them and the actual usage is recorded (rejected: undocumented environment variables for the output cap).
public static class ClaudeCodeArgumentsBuilder
{
    /// <summary>Inline settings JSON that denies every file read (absolute and home paths).</summary>
    internal const string DenyFileReadsSettings = "{\"permissions\":{\"deny\":[\"Read(//**)\",\"Read(~/**)\"]}}";

    public static IReadOnlyList<string> Build(
        string model,
        string systemPrompt,
        string jsonSchema,
        int maxTurns,
        decimal? maxUsdPerCall,
        CredentialKind credentialKind)
    {
        List<string> arguments =
        [
            "-p",
            "--output-format", "json",
            "--json-schema", jsonSchema,
            "--model", model,
            "--system-prompt", systemPrompt,
            "--tools", string.Empty,
            "--disallowedTools", "mcp__*",
            "--strict-mcp-config",
            "--permission-mode", "dontAsk",
            "--no-session-persistence",
            "--max-turns", maxTurns.ToString(CultureInfo.InvariantCulture),
            // DECISION (A1): the empty value loads no user, project or local settings.
            "--setting-sources", string.Empty,
            // Review 1 R1-01, defence in depth: no file read is permitted even if an attachment or tool path appears.
            "--settings", DenyFileReadsSettings,
        ];

        if (maxUsdPerCall is { } usd)
        {
            arguments.Add("--max-budget-usd");
            arguments.Add(usd.ToString("0.######", CultureInfo.InvariantCulture));
        }

        // Bare mode does not read the OAuth token, so it is only for an API key.
        if (credentialKind == CredentialKind.ApiKey)
        {
            arguments.Add("--bare");
        }

        return arguments;
    }
}
