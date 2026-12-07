using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AnalystRunQueuerTests
{
    [Fact] public async Task QueueRejectsArchivedProject() { var f = new AgentApiServiceFixture(); f.Project.Archive(); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(ProjectErrors.Archived, r.Error); }
    [Fact] public async Task QueueRejectsMissingProviderWith409Code() { var f = new AgentApiServiceFixture(); f.Providers.Stored = null; var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal("Agents.ProviderNotConfigured", r.Error.Code); Assert.Equal(ErrorType.Conflict, r.Error.Type); }
    [Fact] public async Task QueueRejectsMaxRoundsReached() { var f = new AgentApiServiceFixture(); for (var i = 1; i <= 3; i++) f.AddRound(i, 0, true, RefinementOutcome.Ready); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.MaxRoundsReached, r.Error); }
    [Fact] public async Task QueueAllowsEvaluationOfAnsweredThirdRound() { var f = new AgentApiServiceFixture(); f.AddRound(1, 0, true, RefinementOutcome.Ready); f.AddRound(2, 0, true, RefinementOutcome.Ready); f.AddRound(3, 1, true); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.True(r.IsSuccess); }
    [Fact] public async Task QueueRejectsOpenRoundWithUnansweredQuestions() { var f = new AgentApiServiceFixture(); f.AddRound(1); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.QuestionsUnanswered, r.Error); }
    [Fact] public async Task QueueTaskNotInBacklogFailsInvalidTransition() { var f = new AgentApiServiceFixture(); Assert.True(f.Task.PromoteManually(Score.Create(5).Value, Actor.Human(f.User), AgentApiServiceFixture.Now).IsSuccess); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(TaskErrors.InvalidTransition, r.Error); }
    [Fact] public async Task QueueRejectsBlockedTask() { var f = new AgentApiServiceFixture(); f.Task.FlagBlocked("waiting", Actor.Human(f.User), AgentApiServiceFixture.Now); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(TaskErrors.InvalidTransition, r.Error); }
    [Fact] public async Task QueueRejectsActiveRun() { var f = new AgentApiServiceFixture(); f.AddActiveRun(); var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(AgentErrors.RunAlreadyActive, r.Error); }
    [Fact] public async Task QueuePreCheckOrderIsArchivedProviderRoundsQuestionsStatusActive() { var f = new AgentApiServiceFixture(); f.Project.Archive(); f.Providers.Stored = null; Assert.Equal(ProjectErrors.Archived, (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Error); f.Project.Unarchive(); Assert.Equal("Agents.ProviderNotConfigured", (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Error.Code); f.ConfigureProvider(); f.AddRound(1, 0, true, RefinementOutcome.Ready); f.AddRound(2, 0, true, RefinementOutcome.Ready); f.AddRound(3, 0, true, RefinementOutcome.Ready); Assert.Equal(RefinementErrors.MaxRoundsReached, (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Error); f.Rounds.Items.Clear(); var open = f.AddRound(1); f.Task.FlagBlocked("x", Actor.Human(f.User), AgentApiServiceFixture.Now); f.AddActiveRun(); Assert.Equal(RefinementErrors.QuestionsUnanswered, (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Error); open.AnswerQuestion(open.Questions[0].Id, CommentId.New(), AgentApiServiceFixture.Now); Assert.Equal(TaskErrors.InvalidTransition, (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Error); f.Task.ClearBlock(Actor.Human(f.User), AgentApiServiceFixture.Now); Assert.Equal(AgentErrors.RunAlreadyActive, (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Error); }
    [Fact] public async Task QueueCopiesBudgetFromProviderConfig() { var f = new AgentApiServiceFixture(); var run = (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Value; Assert.Equal(4096, run.TokenBudget); }
    [Fact] public async Task QueueRaisesQueuedEventWithHumanActor() { var f = new AgentApiServiceFixture(); var run = (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Value; var e = Assert.Single(run.DomainEvents.OfType<AgentRunQueued>()); Assert.Equal(f.User, e.Actor.UserId); }
    [Fact] public async Task QueuePublishesAfterCommit() { var f = new AgentApiServiceFixture(); var run = (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Value; Assert.Equal((run.Id, 0), Assert.Single(f.Dispatcher.Published)); Assert.Equal(1, f.Uow.Saves); }
    [Fact] public async Task QueueMapsUniqueViolationToRunAlreadyActive() { var f = new AgentApiServiceFixture(); f.Uow.NextError = ConcurrencyErrors.PreconditionFailed; var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.Equal(AgentErrors.RunAlreadyActive, r.Error); }
    [Fact] public async Task QueueSucceedsWhenPublishFails() { var f = new AgentApiServiceFixture(); f.Dispatcher.Fail = true; var r = await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now); Assert.True(r.IsSuccess); Assert.Contains("AgentRunPublishFailed", f.Log.Warnings); }
    [Fact] public async Task QueueCreatesAnAnalystRun() { var f = new AgentApiServiceFixture(); var run = (await f.Queuer.QueueAsync(f.Task.Id, f.User, AgentApiServiceFixture.Now)).Value; Assert.Equal(AgentRunKind.Analyst, run.Kind); }
}
