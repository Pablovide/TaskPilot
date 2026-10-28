using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

public sealed record LlmOutputSchema
{
    private LlmOutputSchema(string jsonSchema, Type outputType) { JsonSchema = jsonSchema; OutputType = outputType; }
    public string JsonSchema { get; }
    public Type OutputType { get; }
    public static Result<LlmOutputSchema> Create(string? jsonSchema, Type? outputType) =>
        string.IsNullOrWhiteSpace(jsonSchema) || outputType is null
            ? Result.Failure<LlmOutputSchema>(LlmErrors.InvalidRequest)
            : Result.Success(new LlmOutputSchema(jsonSchema, outputType));
}
