namespace TaskPilot.Domain.Agents.Llm;

/// <summary>Four characters per token, rounded up; 0 for an empty text (3.5b C6).</summary>
public sealed class CharacterTokenEstimator : ITokenEstimator
{
    private const int CharactersPerToken = 4;

    public int Estimate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return (text.Length / CharactersPerToken) + (text.Length % CharactersPerToken == 0 ? 0 : 1);
    }
}
