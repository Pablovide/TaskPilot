using System.Text;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>The conversation as one text block for stdin (A11, ADR 0148, golden-tested).</summary>
// DECISION: the content is passed verbatim, without escaping text that looks like a role marker: untrusted content is already
// delimited by the PromptBuilder, and rewriting it would change repository text the model must quote exactly.
public static class ClaudeCodeStdinFormatter
{
    public const string ClosingLine = "Answer with the JSON object only.";

    public static string Format(IReadOnlyList<LlmMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var text = new StringBuilder();
        foreach (var message in messages)
        {
            text.Append(message.Role == LlmMessageRole.Assistant ? "<<<ASSISTANT>>>" : "<<<USER>>>")
                .Append('\n')
                .Append(message.Content)
                .Append("\n\n");
        }

        return text.Append(ClosingLine).Append('\n').ToString();
    }
}
