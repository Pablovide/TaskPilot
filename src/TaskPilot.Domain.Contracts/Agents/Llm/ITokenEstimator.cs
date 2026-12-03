namespace TaskPilot.Domain.Agents.Llm;

/// <summary>Provider-neutral estimate of how many tokens a text takes, for budgets (3.5b G7, C6).</summary>
public interface ITokenEstimator
{
    int Estimate(string text);
}
