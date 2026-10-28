using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Domain.Agents.Llm;

public interface ILlmClientFactory
{
    ILlmClient Create(AiProviderConfig configuration);
}
