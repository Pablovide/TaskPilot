using System.Text;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>The text of a context under its token budget. Nothing that does not fit is ever appended.</summary>
// DECISION (3.5b, ADR 0109): the budget is spent with the sum of the estimates of the parts. With characters / 4 rounded up
// that sum is never below the estimate of the whole text, so the budget holds; at most one token per part is left unused.
// Rejected: estimating the whole text again after each part, which is quadratic.
internal sealed class ContextBuffer
{
    private readonly ITokenEstimator _estimator;
    private readonly int _budget;
    private readonly StringBuilder _text = new();
    private int _spent;

    public ContextBuffer(ITokenEstimator estimator, int budget)
    {
        _estimator = estimator;
        _budget = budget;
        Remaining = budget;
    }

    public int Remaining { get; private set; }

    public int Estimate(string part) => _estimator.Estimate(part);

    public bool TryAppend(string part)
    {
        var tokens = _estimator.Estimate(part);
        if (tokens > Remaining)
        {
            return false;
        }

        _text.Append(part);
        _spent += tokens;
        Remaining = _budget - _spent;
        return true;
    }

    /// <summary>Spends what is left, so nothing more is appended.</summary>
    public void Close() => Remaining = 0;

    public override string ToString() => _text.ToString();
}
