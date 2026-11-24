namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>The first place where an instance leaves its schema. <see cref="Path"/> is JSONPath-like (<c>$.questions[1]</c>); the message never contains the offending value.</summary>
public sealed record LlmSchemaViolation(string Path, string Message)
{
    public override string ToString() => $"{Path}: {Message}";
}
