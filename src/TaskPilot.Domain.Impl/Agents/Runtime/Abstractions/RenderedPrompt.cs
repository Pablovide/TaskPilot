using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>A rendered request with its estimated prompt size and the sections that had to be shrunk to fit.</summary>
public sealed record RenderedPrompt(LlmRequest Request, int EstimatedPromptTokens, IReadOnlyList<string> ShrunkSections);
