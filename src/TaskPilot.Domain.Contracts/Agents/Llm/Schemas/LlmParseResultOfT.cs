namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>Outcome of <see cref="LlmOutputParser.Parse{T}"/>: the bound value, or the first violation (a path and a message, never the model text).</summary>
public sealed record LlmParseResult<T>
{
    private readonly T? _value;

    internal LlmParseResult(T? value, LlmSchemaViolation? violation)
    {
        _value = value;
        Violation = violation;
    }

    public bool IsSuccess => Violation is null;

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("The value of a failed parse cannot be accessed.");

    public LlmSchemaViolation? Violation { get; }
}
