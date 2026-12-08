using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Infrastructure.Seeding;

/// <summary>
/// Writes the demo team, members, projects and tasks through the domain factories, in one unit of work.
/// Idempotent by natural key: when the demo team already exists nothing is written.
/// </summary>
// DECISION: lives in Infrastructure/Seeding: it spans the Identity, Projects, Tasks and Agents modules, which the Domain
// convention tests forbid for a Domain type; it only talks to Domain ports and factories, so it needs no EF types.
// DECISION: the idempotency gate is the team name because ITeamRepository has no lookup by name; everything is saved in
// one SaveChanges, so a crash leaves either the whole demo set or none of it.
public sealed class DemoDataSeeder(
    IUserRepository users,
    ITeamRepository teams,
    IProjectRepository projects,
    ITaskItemRepository tasks,
    IRefinementRoundRepository rounds,
    IAiProviderConfigRepository aiProviders,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    TimeProvider clock) : IDemoDataSeeder
{
    // 3.6 (C7): rounds need a rationale; seeded rounds have no analyst run.
    private const string SeedRationale = "Demo data: estimated when the sample project was seeded.";

    public const string TeamNameValue = "Demo Team";

    private const string AdaEmail = "ada@taskpilot.example";
    private const string GraceEmail = "grace@taskpilot.example";

    // DECISION: a member in no team, so end-to-end tests have a user who cannot see any project (404 over 403, ADR 0033).
    private const string OutsiderEmail = "outsider@taskpilot.example";

    public async Task<DemoSeedOutcome> SeedAsync(string adminEmail, string memberPassword, CancellationToken cancellationToken = default)
    {
        var teamName = Must(TeamName.Create(TeamNameValue));
        if (await teams.ExistsByNameAsync(teamName, cancellationToken))
        {
            return DemoSeedOutcome.AlreadySeeded;
        }

        var admin = await users.GetByEmailAsync(Must(Email.Create(adminEmail)), cancellationToken);
        if (admin is null || admin.Role != Role.Admin)
        {
            return DemoSeedOutcome.AdminMissing;
        }

        var now = clock.GetUtcNow();
        var ada = await EnsureMemberAsync(admin, AdaEmail, "Ada Lovelace", memberPassword, now, cancellationToken);
        var grace = await EnsureMemberAsync(admin, GraceEmail, "Grace Hopper", memberPassword, now, cancellationToken);
        await EnsureMemberAsync(admin, OutsiderEmail, "Olive Outsider", memberPassword, now, cancellationToken);

        var team = Must(Team.Create(teamName, nameTaken: false, now));
        foreach (var member in new[] { admin, ada, grace })
        {
            Must(team.AddMember(member.Id, now));
        }

        await teams.AddAsync(team, cancellationToken);

        var people = new Dictionary<string, Actor>
        {
            ["admin"] = Actor.Human(admin.Id),
            ["ada"] = Actor.Human(ada.Id),
            ["grace"] = Actor.Human(grace.Id),
            ["agent"] = Actor.Agent(),
        };

        foreach (var spec in Projects)
        {
            var key = Must(ProjectKey.Create(spec.Key));
            if (await projects.ExistsByKeyAsync(key, cancellationToken))
            {
                continue;
            }

            var project = Must(Project.Create(Must(ProjectName.Create(spec.Name)), key, spec.Description, keyTaken: false, now));
            Must(project.GrantAccess(team.Id, admin.Id, Role.Admin, now));
            await projects.AddAsync(project, cancellationToken);

            var position = 0m;
            for (var i = 0; i < spec.Tasks.Length; i++)
            {
                position += 1024m;

                // DECISION (task 3.4, WS1 request): each task's history happens in the past, two hours apart per task and one
                // minute per step, so its activity entries have distinct, increasing OccurredAt values (ListTaskActivity breaks
                // ties by a random Guid). Users, team and project keep `now`.
                var startedAt = now.AddHours(-(spec.Tasks.Length - i) * 2);
                await AddTaskAsync(project, spec.Tasks[i], people, position, startedAt, cancellationToken);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return DemoSeedOutcome.Seeded;
    }

    // DECISION (task 3.5a, C13): the AI seed is independent of the demo-data gate (a database seeded before 3.5a still gets it) and
    // idempotent: an existing configuration, whatever its kind, is never overwritten. Max tokens per run 50000 (a seed default; the
    // admin changes it in the UI). No API key: Ollama does not use one, so no protector is involved.
    public const int SeedMaxTokensPerRun = 50000;

    public async Task<bool> SeedOllamaProviderAsync(
        string adminEmail, string model, Uri endpoint, CancellationToken cancellationToken = default)
    {
        if (await aiProviders.GetAsync(cancellationToken) is not null)
        {
            return false;
        }

        var admin = await users.GetByEmailAsync(Must(Email.Create(adminEmail)), cancellationToken);
        if (admin is null || admin.Role != Role.Admin)
        {
            return false;
        }

        var config = Must(AiProviderConfig.Configure(
            ProviderKind.Ollama, model, endpoint, apiKey: null, SeedMaxTokensPerRun, admin.Id, Role.Admin, clock.GetUtcNow()));
        await aiProviders.AddAsync(config, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<User> EnsureMemberAsync(
        User admin, string email, string displayName, string password, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var parsed = Must(Email.Create(email));
        var existing = await users.GetByEmailAsync(parsed, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var user = Must(User.Create(
            admin,
            parsed,
            Must(DisplayName.Create(displayName)),
            Must(PasswordHash.Create(passwordHasher.Hash(password))),
            Role.Member,
            emailTaken: false,
            now));
        await users.AddAsync(user, cancellationToken);
        return user;
    }

    private async Task AddTaskAsync(
        Project project,
        DemoTask spec,
        Dictionary<string, Actor> people,
        decimal position,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        var step = 0;
        DateTimeOffset Next() => startedAt.AddMinutes(step++);

        var now = Next();
        var reporter = people["admin"];
        var task = Must(TaskItem.Create(
            project.Id, Must(project.ReserveTaskNumber()), spec.Title, spec.Description, reporter, position, now));

        if (spec.Status != TaskStatus.Backlog)
        {
            var score = Must(Score.Create(spec.Score));
            var round = Must(RefinementRound.Create(
                task.Id, 0, RefinementRound.DefaultMaxRounds, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, score, [], SeedRationale, producedBy: null, now));
            Must(round.Evaluate(RefinementOutcome.Ready, score, SeedRationale, evaluatedBy: null, now));
            await rounds.AddAsync(round, cancellationToken);
            Must(task.PromoteToToDo(Must(round.ToReadyRefinement()), reporter, Next()));
        }

        var assignee = spec.Assignee is null ? null : people[spec.Assignee];
        if (assignee is not null)
        {
            Must(task.Assign(assignee, reporter, Next()));
        }

        var by = assignee ?? reporter;
        if (spec.Status >= TaskStatus.Doing)
        {
            Must(task.StartDoing(by, Next()));
        }

        if (spec.Status >= TaskStatus.Review)
        {
            Must(task.SendToReview(by, Next()));
        }

        if (spec.Status == TaskStatus.Done)
        {
            Must(task.Complete(reporter, Next()));
        }

        if (spec.BlockedReason is not null)
        {
            Must(task.FlagBlocked(spec.BlockedReason, by, Next()));
        }

        await tasks.AddAsync(task, cancellationToken);
    }

    private static T Must<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"Demo seed data violates a domain rule: {result.Error.Code}.");

    private static void Must(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"Demo seed data violates a domain rule: {result.Error.Code}.");
        }
    }

    private sealed record DemoTask(
        string Title,
        string Description,
        TaskStatus Status,
        int Score = 0,
        string? Assignee = null,
        string? BlockedReason = null);

    private sealed record DemoProject(string Key, string Name, string Description, DemoTask[] Tasks);

    private static readonly DemoProject[] Projects =
    [
        new(
            "TP",
            "TaskPilot Platform",
            "Core platform: API, board and agent pipeline.",
            [
                new("Define export formats for reports", "Decide which formats the report export supports.", TaskStatus.Backlog),
                new("Investigate flaky nightly build", "The nightly build fails about one run in ten.", TaskStatus.Backlog),
                new("Add password reset email template", "Template for the reset link email.", TaskStatus.ToDo, 3, "grace"),
                new("Migrate CI to the new runner", "Move the pipeline to the new runner pool.", TaskStatus.ToDo, 5, "ada", "Waiting for infrastructure access"),
                new("Implement rate limiting on public endpoints", "Fixed window limiter on anonymous routes.", TaskStatus.Doing, 8, "agent"),
                new("Fix pagination off-by-one", "The last page repeats the final item.", TaskStatus.Doing, 3, "ada"),
                new("Refactor notification service", "Split delivery from templating.", TaskStatus.Review, 5, "grace"),
                new("Set up project skeleton", "Solution layout and CI.", TaskStatus.Done, 2, "ada"),
                new("Configure logging pipeline", "Structured logs with trace ids.", TaskStatus.Done, 3, "grace"),
            ]),
        new(
            "MOB",
            "Mobile App",
            "Companion app for reviewing the board on the go.",
            [
                new("Design onboarding screens", "Three-step onboarding flow.", TaskStatus.Backlog),
                new("Offline sync prototype", "Queue edits while offline and replay them.", TaskStatus.Doing, 5, "ada"),
            ]),
        new(
            "WEB",
            "Website Revamp",
            "Marketing site refresh.",
            [
                new("Update landing page copy", "New headline and feature list.", TaskStatus.ToDo, 2, "grace"),
                new("Optimise hero image", "Serve responsive formats.", TaskStatus.Review, 3, "ada"),
            ]),
    ];
}
