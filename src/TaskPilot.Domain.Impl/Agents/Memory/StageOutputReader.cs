using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>
/// Tolerant reads of the stored stage outputs (C6, C9: camelCase JSON of the stage records) for the summary and the hand-back. A
/// value that is missing or not readable is null; it never throws, because a summary must be written whatever the run stored
/// (P4: "always available even after a crash"). Everything read here is model output: data for humans and for later prompts.
/// </summary>
internal static class StageOutputReader
{
    /// <summary>The last stage of <paramref name="stage"/> kind, or null.</summary>
    public static StageExecution? Last(AgentRun run, PipelineStage stage) => run.Stages.LastOrDefault(s => s.Stage == stage);

    /// <summary>A string property of a stage output JSON object, or null.</summary>
    public static string? Text(string? json, string property)
    {
        using var document = Parse(json);
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    /// The edited paths with their kind and number of edits, in first-seen order, from an edits array (the proposal's
    /// <c>EditsJson</c>) or an implementer output (its <c>edits</c> property).
    /// </summary>
    public static IReadOnlyList<(string Path, EditKind Kind, int Count)> Edits(string? json)
    {
        using var document = Parse(json);
        if (document is null)
        {
            return [];
        }

        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("edits", out var edits))
        {
            root = edits;
        }

        if (root.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var files = new List<(string Path, EditKind Kind, int Count)>();
        foreach (var edit in root.EnumerateArray())
        {
            if (edit.ValueKind != JsonValueKind.Object
                || !edit.TryGetProperty("path", out var pathElement) || pathElement.ValueKind != JsonValueKind.String
                || pathElement.GetString() is not { Length: > 0 } path)
            {
                continue;
            }

            var kind = edit.TryGetProperty("kind", out var kindElement) && kindElement.ValueKind == JsonValueKind.String
                && Enum.TryParse<EditKind>(kindElement.GetString(), ignoreCase: true, out var parsed)
                    ? parsed
                    : EditKind.Modify;
            var index = files.FindIndex(f => f.Path == path);
            if (index < 0)
            {
                files.Add((path, kind, 1));
            }
            else
            {
                files[index] = (path, files[index].Kind, files[index].Count + 1);
            }
        }

        return files;
    }

    /// <summary>The missing-context question of the stage that escalated the run (C4), or null.</summary>
    public static string? MissingContextQuestion(AgentRun run)
    {
        var asking = run.Stages.LastOrDefault(s => s.Outcome == StageOutcome.MissingContext);
        return asking is null ? null : Text(asking.Output, "missingContext");
    }

    private static JsonDocument? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
