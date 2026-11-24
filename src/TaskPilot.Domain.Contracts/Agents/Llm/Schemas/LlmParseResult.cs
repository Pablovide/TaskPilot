namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>Factories of <see cref="LlmParseResult{T}"/>.</summary>
public static class LlmParseResult
{
    public static LlmParseResult<T> Success<T>(T value) => new(value, null);

    public static LlmParseResult<T> Fail<T>(LlmSchemaViolation violation)
    {
        ArgumentNullException.ThrowIfNull(violation);

        return new LlmParseResult<T>(default, violation);
    }
}
