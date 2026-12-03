using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Runs;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

public sealed class RefinementCommandsTests
{
    [Fact] public async Task AnswerCreatesHumanCommentAndLinksIt() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1); var q = round.Questions[0]; var r = await f.RefinementCommands.AnswerAsync(round.Id, q.Id, f.User, "Use OAuth.", AgentApiServiceFixture.Now); Assert.True(r.IsSuccess); Assert.Equal(f.User, f.Task.Comments.Single().Author.UserId); Assert.Equal(f.Task.Comments.Single().Id, q.AnswerCommentId); }
    [Fact] public async Task AnswerOfLastQuestionQueuesReevaluation() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1); var r = await f.RefinementCommands.AnswerAsync(round.Id, round.Questions[0].Id, f.User, "OAuth.", AgentApiServiceFixture.Now); Assert.True(r.Value.ReevaluationQueued); Assert.NotNull(r.Value.Run); }
    [Fact] public async Task AnswerOfNotLastQuestionDoesNotQueue() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1, 2); var r = await f.RefinementCommands.AnswerAsync(round.Id, round.Questions[0].Id, f.User, "OAuth.", AgentApiServiceFixture.Now); Assert.False(r.Value.ReevaluationQueued); Assert.Empty(f.Runs.Items); }
    [Fact] public async Task AnswerKeepsAnswerWhenReevaluationPreCheckFails() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1); f.Providers.Stored = null; var r = await f.RefinementCommands.AnswerAsync(round.Id, round.Questions[0].Id, f.User, "OAuth.", AgentApiServiceFixture.Now); Assert.True(r.IsSuccess); Assert.False(r.Value.ReevaluationQueued); Assert.Equal("Agents.ProviderNotConfigured", r.Value.ReevaluationNotQueuedReason); Assert.Single(f.Task.Comments); }
    [Fact] public async Task AnswerRejectsClosedRound() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1, 0, true, RefinementOutcome.Ready); var r = await f.RefinementCommands.AnswerAsync(round.Id, RefinementQuestionId.New(), f.User, "x", AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.NotOpen, r.Error); }
    [Fact] public async Task AnswerRejectsAlreadyAnsweredQuestion() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1, 1, true); var r = await f.RefinementCommands.AnswerAsync(round.Id, round.Questions[0].Id, f.User, "x", AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.AlreadyAnswered, r.Error); }
    [Fact] public async Task AnswerRejectsQuestionOfOtherRound() { var f = new AgentApiServiceFixture(); var one = f.AddRound(1); var two = f.AddRound(2); var r = await f.RefinementCommands.AnswerAsync(one.Id, two.Questions[0].Id, f.User, "x", AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.QuestionNotFound, r.Error); }
    [Fact] public async Task AnswerRejectsEmptyBody() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1); var r = await f.RefinementCommands.AnswerAsync(round.Id, round.Questions[0].Id, f.User, "  ", AgentApiServiceFixture.Now); Assert.Equal(TaskErrors.CommentBodyRequired, r.Error); }
    [Fact] public async Task ConfirmRejectsAfterPromotion() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1, 0, true, RefinementOutcome.Ready); f.Task.PromoteManually(Score.Create(5).Value, Actor.Human(f.User), AgentApiServiceFixture.Now); var r = await f.RefinementCommands.ConfirmScoreAsync(round.Id, 8, f.User, null, AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.AlreadyPromoted, r.Error); }
    [Fact] public async Task ConfirmRejectsRoundNotReady() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1); var r = await f.RefinementCommands.ConfirmScoreAsync(round.Id, 8, f.User, null, AgentApiServiceFixture.Now); Assert.Equal(RefinementErrors.NotReady, r.Error); }
    [Fact] public async Task ConfirmSetsScoreOnReadyRoundOfBacklogTask() { var f = new AgentApiServiceFixture(); var round = f.AddRound(1, 0, true, RefinementOutcome.Ready); var r = await f.RefinementCommands.ConfirmScoreAsync(round.Id, 8, f.User, null, AgentApiServiceFixture.Now); Assert.True(r.IsSuccess); Assert.Equal(8, r.Value.ConfirmedScore!.Value.Value); }
}
