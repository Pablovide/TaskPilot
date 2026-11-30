using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class RepositorySyncFailuresTests
{
    [Theory]
    [InlineData(RepositorySyncFailure.HostNotAllowed, "Host not allowed.")]
    [InlineData(RepositorySyncFailure.AuthenticationFailed, "Authentication failed.")]
    [InlineData(RepositorySyncFailure.RepositoryNotFound, "Repository not found.")]
    [InlineData(RepositorySyncFailure.DefaultBranchNotFound, "Default branch not found.")]
    [InlineData(RepositorySyncFailure.TimedOut, "Timed out.")]
    [InlineData(RepositorySyncFailure.RepositoryTooLarge, "Repository too large.")]
    [InlineData(RepositorySyncFailure.NetworkError, "Network error.")]
    public void EachReasonHasItsFixedMessageAndRoundTripsThroughItsError(RepositorySyncFailure failure, string message)
    {
        var error = RepositorySyncFailures.ToError(failure);

        Assert.Equal(message, RepositorySyncFailures.MessageFor(failure));
        Assert.Equal(message, error.Description);
        Assert.Equal($"RepositorySync.{failure}", error.Code);
        Assert.True(RepositorySyncFailures.TryGetFailure(error, out var read));
        Assert.Equal(failure, read);
        Assert.True(message.Length <= RepositoryLink.LastSyncErrorMaxLength);
    }

    [Fact]
    public void EveryReasonIsListedAbove() => Assert.Equal(7, Enum.GetValues<RepositorySyncFailure>().Length);

    [Fact]
    public void AnotherErrorIsNotASyncFailure()
    {
        Assert.False(RepositorySyncFailures.TryGetFailure(ProjectErrors.RepositoryNotSynced, out _));
        Assert.False(RepositorySyncFailures.TryGetFailure(DomainError.None, out _));
    }

    [Fact]
    public void AnUndefinedReasonIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => RepositorySyncFailures.MessageFor((RepositorySyncFailure)99));
}
