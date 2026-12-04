namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// Reads versioned prompt templates (system instructions) shipped as embedded resources (R3). Templates are trusted text
/// written by developers; they never contain task data or secrets.
/// </summary>
public interface IPromptTemplateStore
{
    /// <summary>The template text; throws <see cref="KeyNotFoundException"/> when the id is unknown (a programming error).</summary>
    string GetTemplate(PromptTemplateId id);
}
