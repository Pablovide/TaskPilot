using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// Maps the analyst's inputs (R7) to the prompt sections of R3. Every section with task, comment, round or repository text is
/// untrusted (escaped and delimited by the builder); only <see cref="LimitsSection"/>, written here from configuration, is trusted.
/// </summary>
public static class AnalystPromptInput
{
    /// <summary>The analyst template, <c>Prompts/analyst.v1.md</c>.</summary>
    public static PromptTemplateId Template { get; } = PromptTemplateId.Create("analyst", 1);

    /// <summary>Trusted section with the round number and the question limit of this run.</summary>
    // DECISION: the question limit is configurable (Agents__Analyst__MaxQuestionsPerRound), so it cannot live in the versioned
    // template; a small trusted section states it. Rejected: templating the number into the system text (the template store
    // serves fixed text and the golden prompt would change with configuration).
    public const string LimitsSection = "limits";

    /// <summary>Repository-context text when the project has no link or no successful sync, or the provider fails (R7).</summary>
    public const string NoRepositoryLinked = "No repository linked";

    /// <summary>Repository-context text when no token budget is left for it (the helper then escalates on the budget).</summary>
    public const string NoRepositoryBudget = "Repository context omitted: no token budget left";

    /// <summary>The shrink order of R4: repository context first, then the conversation; the other sections never shrink.</summary>
    public const int RepositoryShrinkOrder = 1;

    /// <summary>See <see cref="RepositoryShrinkOrder"/>.</summary>
    public const int ConversationShrinkOrder = 2;

    /// <summary>
    /// The prompt allowance of the next call: the run's remaining budget minus the output reserve (R4), at least 1 so a section
    /// budget is always positive; the helper refuses the call when the real remainder does not fit.
    /// </summary>
    public static int CallBudget(int tokenBudget, long tokensUsed, int maxOutputTokens)
    {
        var remaining = tokenBudget - tokensUsed - maxOutputTokens;
        return (int)Math.Clamp(remaining, 1, int.MaxValue);
    }

    /// <summary>The repository-context share of <paramref name="callBudget"/> (R7, <c>Agents__Analyst__RepositoryContextShare</c>).</summary>
    public static int RepositoryBudget(int callBudget, double share) => (int)Math.Floor(callBudget * share);

    /// <summary>Builds the sections in prompt order: task, conversation, previous rounds, repository context, limits.</summary>
    /// <param name="task">The task (its comments are the conversation, oldest first).</param>
    /// <param name="taskKey">The task key, for example <c>TP-7</c>.</param>
    /// <param name="rounds">Every round of the task, in any order.</param>
    /// <param name="repositoryContext">The repository section text (context with its commit, or <see cref="NoRepositoryLinked"/>).</param>
    /// <param name="roundNumber">The round this run evaluates (Open round) or opens.</param>
    /// <param name="maxRounds">The configured maximum of rounds.</param>
    /// <param name="maxQuestions">The configured maximum of questions per round.</param>
    /// <param name="callBudget">See <see cref="CallBudget"/>.</param>
    /// <param name="repositoryBudget">See <see cref="RepositoryBudget"/>.</param>
    public static IReadOnlyList<PromptSection> BuildSections(
        TaskItem task,
        string taskKey,
        IReadOnlyList<RefinementRound> rounds,
        string repositoryContext,
        int roundNumber,
        int maxRounds,
        int maxQuestions,
        int callBudget,
        int repositoryBudget)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(rounds);
        ArgumentException.ThrowIfNullOrWhiteSpace(taskKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryContext);
        ArgumentOutOfRangeException.ThrowIfLessThan(callBudget, 1);

        return
        [
            new(PromptSectionNames.Task, TaskText(task, taskKey), callBudget, null, IsUntrusted: true),
            new(PromptSectionNames.Conversation, ConversationText(task), callBudget, ConversationShrinkOrder, IsUntrusted: true),
            new(PromptSectionNames.PreviousRounds, RoundsText(task, rounds), callBudget, null, IsUntrusted: true),
            new(PromptSectionNames.RepositoryContext, repositoryContext, Math.Max(1, repositoryBudget), RepositoryShrinkOrder, IsUntrusted: true),
            new(LimitsSection, LimitsText(rounds, roundNumber, maxRounds, maxQuestions), callBudget, null, IsUntrusted: false),
        ];
    }

    private static string TaskText(TaskItem task, string taskKey)
    {
        var text = new StringBuilder();
        text.Append("Key: ").AppendLine(taskKey);
        text.Append("Title: ").AppendLine(task.Title);
        text.Append("Status: ").AppendLine(task.Status.ToString());
        text.Append("Score: ").AppendLine(task.Score is { } score ? score.ToString() : "none");
        text.AppendLine("Description:");
        text.Append(string.IsNullOrWhiteSpace(task.Description) ? "(empty)" : task.Description);
        return Lf(text);
    }

    // DECISION: comments carry the author kind only ("human" / "agent"), never a person's name or id: the model needs who is
    // a human, not who exactly, and names are personal data that need not reach a provider.
    private static string ConversationText(TaskItem task)
    {
        if (task.Comments.Count == 0)
        {
            return "No comments yet.";
        }

        var text = new StringBuilder();
        // OrderBy is stable: comments with the same timestamp keep the order in which they were added.
        foreach (var comment in task.Comments.OrderBy(c => c.CreatedAt))
        {
            if (text.Length > 0)
            {
                text.AppendLine();
            }

            text.Append('[').Append(Timestamp(comment.CreatedAt)).Append("] ")
                .Append(comment.Author.IsAgent ? "agent" : "human").Append(": ")
                .Append(comment.Body);
        }

        return Lf(text);
    }

    private static string RoundsText(TaskItem task, IReadOnlyList<RefinementRound> rounds)
    {
        if (rounds.Count == 0)
        {
            return "No previous rounds.";
        }

        var bodies = task.Comments.ToDictionary(c => c.Id, c => c.Body);
        var text = new StringBuilder();
        foreach (var round in rounds.OrderBy(r => r.RoundNumber))
        {
            if (text.Length > 0)
            {
                text.AppendLine().AppendLine();
            }

            text.Append(CultureInfo.InvariantCulture, $"Round {round.RoundNumber} ({round.Outcome}), proposed score {round.ProposedScore}");
            if (round.SupersededAt is not null)
            {
                text.Append(", superseded by a manual retry");
            }

            text.AppendLine();
            text.Append("Rationale: ").Append(round.Rationale);
            if (round.EvaluationRationale is { } evaluation)
            {
                text.AppendLine().Append("Evaluation: ").Append(evaluation);
            }

            for (var i = 0; i < round.Questions.Count; i++)
            {
                var question = round.Questions[i];
                var answer = question.AnswerCommentId is { } answerId && bodies.TryGetValue(answerId, out var body)
                    ? body
                    : "(not answered)";
                text.AppendLine().Append(CultureInfo.InvariantCulture, $"Question {i + 1}: ").Append(question.Text);
                text.AppendLine().Append(CultureInfo.InvariantCulture, $"Answer {i + 1}: ").Append(answer);
            }
        }

        return Lf(text);
    }

    private static string LimitsText(IReadOnlyList<RefinementRound> rounds, int roundNumber, int maxRounds, int maxQuestions)
    {
        var evaluatesOpen = rounds.Any(r => r.RoundNumber == roundNumber && r.Outcome == RefinementOutcome.Open);
        var verb = evaluatesOpen ? "evaluates the answers of" : "opens";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"This run {verb} round {roundNumber} of at most {maxRounds}.\nAsk at most {maxQuestions} questions when the task is not ready.");
    }

    private static string Timestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    // Stable text on every platform: the golden prompt compares byte for byte.
    private static string Lf(StringBuilder text) => text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
}
