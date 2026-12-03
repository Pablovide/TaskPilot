using System.Reflection;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// Registers an assembly whose embedded <c>Prompts/*.md</c> resources are prompt templates (ADR 0117). Added with
/// <see cref="AgentRuntimeServiceCollectionExtensions.AddPromptTemplates"/> by each handler module (WS2: the analyst).
/// </summary>
public sealed record PromptTemplateAssembly(Assembly Assembly);
