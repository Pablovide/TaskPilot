using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

public sealed class DeliveryValuesTests
{
    [Fact]
    public void CommitSubjectIsOneCleanLineOfAtMost72Characters()
    {
        Assert.Equal("TP-1: Fix the login redirect", Subject("  Fix\r\n\tthe \u0000 login\u2028redirect  "));
        Assert.Equal("TP-1: safetext", Subject("safe\u202E\u200Btext"));
        Assert.Equal("TP-1", Subject(" \n "));
        Assert.Equal("TP-1", Subject(null));
        Assert.Equal("TP-1: ab", Subject("a\uD83Db"));

        var exact = Subject(new string('x', 66));
        Assert.Equal((72, false), (exact.Length, exact.EndsWith('…')));

        var cut = Subject(new string('x', 67));
        Assert.Equal((72, true), (cut.Length, cut.EndsWith('…')));

        // The emoji would be split at the limit, so all of it goes.
        var emoji = Subject(new string('x', 64) + "😀" + "tail");
        Assert.Equal("TP-1: " + new string('x', 64) + "…", emoji);

        Assert.Equal(AgentErrors.CommitSubjectInvalid, CommitSubject.Create(" ", "Title").Error);
        Assert.Equal(cut, CommitSubject.FromStored(cut).Value.Value);
        Assert.All(new[] { null, "", "two\nlines", new string('x', 73) }, s => Assert.True(CommitSubject.FromStored(s).IsFailure));
    }

    [Theory]
    [InlineData(".github/workflows/ci.yml", true)]
    [InlineData(".GitHub/dependabot.yml", true)]
    [InlineData("services/api/.github/workflows/build.yml", true)]
    [InlineData(".gitlab/ci/build.yml", true)]
    [InlineData("a/.GITLAB/x", true)]
    [InlineData(".gitlab-ci.yml", true)]
    [InlineData("deploy/.GitLab-CI.yml", true)]
    [InlineData("bitbucket-pipelines.yml", true)]
    [InlineData("sub/dir/Bitbucket-Pipelines.YML", true)]
    [InlineData(".github", true)]
    [InlineData("a\\.github\\workflows\\ci.yml", true)]
    [InlineData(".circleci/config.yml", true)]
    [InlineData("a/.Buildkite/pipeline.yml", true)]
    [InlineData(".woodpecker/build.yaml", true)]
    [InlineData(".travis.yml", true)]
    [InlineData("sub/JENKINSFILE", true)]
    [InlineData("azure-pipelines.yml", true)]
    [InlineData("azure-pipelines.yaml", true)]
    [InlineData(".drone.yml", true)]
    [InlineData(".woodpecker.yml", true)]
    [InlineData("AppVeyor.yml", true)]
    [InlineData("a/.appveyor.yml", true)]
    [InlineData("Jenkinsfile.md", false)]
    [InlineData("CODEOWNERS", false)]
    [InlineData(".gitmodules", false)]
    [InlineData("src/github/Client.cs", false)]
    [InlineData("docs/.github.md", false)]
    [InlineData(".gitlab-ci.yml.md", false)]
    [InlineData("bitbucket-pipelines.yml/readme.md", false)]
    [InlineData(".gitignore", false)]
    [InlineData("", false)]
    public void CiPathsAreRecognisedAtAnyDepthAndCase(string path, bool expected) =>
        Assert.Equal(expected, CiPaths.IsCiFile(path));

    [Theory]
    [InlineData(12, "https://github.com/org/repo/pull/12", true)]
    [InlineData(12, "https://GitHub.com/org/repo/pull/12", true)]
    [InlineData(0, "https://github.com/org/repo/pull/0", false)]
    [InlineData(12, "http://github.com/org/repo/pull/12", false)]
    [InlineData(12, "https://github.com.evil.test/org/repo/pull/12", false)]
    [InlineData(12, "https://github.com:8443/org/repo/pull/12", false)]
    [InlineData(12, "https://github.com@evil.test/pull/12", false)]
    [InlineData(12, "javascript:alert(1)", false)]
    [InlineData(12, "", false)]
    [InlineData(12, null, false)]
    public void APullRequestAddressIsHttpsOnTheHostOfTheRepository(int number, string? url, bool valid)
    {
        var result = PullRequestReference.Create(number, url, DeliveryTestData.Repository);

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            Assert.Equal(AgentErrors.PullRequestReferenceInvalid, result.Error);
        }
    }

    [Fact]
    public void AnAddressThatIsTooLongIsRefused() => Assert.True(PullRequestReference.Create(
        1, "https://github.com/" + new string('a', PullRequestReference.UrlMaxLength), DeliveryTestData.Repository).IsFailure);

    [Fact]
    public void EveryFailureHasAFixedTextAndTravelsAsAnError()
    {
        foreach (var failure in Enum.GetValues<AgentDeliveryFailure>())
        {
            var error = AgentDeliveryFailures.ToError(failure);

            Assert.Equal(("AgentDelivery." + failure, AgentDeliveryFailures.MessageFor(failure)), (error.Code, error.Description));
            Assert.True(AgentDeliveryFailures.TryGetFailure(error, out var read));
            Assert.Equal(failure, read);

            // Every code ends somewhere: the conflict, Failed, or Pushed.
            Assert.True(failure == AgentDeliveryFailure.BranchMoved
                || AgentDeliveryFailures.EndsAsFailed(failure) || AgentDeliveryFailures.KeepsPushed(failure));
        }

        Assert.False(AgentDeliveryFailures.TryGetFailure(AgentErrors.DeliveryInProgress, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => AgentDeliveryFailures.MessageFor((AgentDeliveryFailure)99));
    }

    private static string Subject(string? title) => CommitSubject.Create("TP-1", title).Value.Value;

    [Theory]
    [InlineData("[skip ci] Add login", "TP-1: (skip ci) Add login")]
    [InlineData("Add [ CI  Skip ]", "TP-1: Add ( CI Skip )")]
    [InlineData("[no ci][skip actions][Actions-Skip]", "TP-1: (no ci)(skip actions)(Actions-Skip)")]
    [InlineData("[skip travis-ci][travis ci skip]", "TP-1: (skip travis-ci)(travis ci skip)")]
    [InlineData("[[skip ci]]", "TP-1: [(skip ci)]")]
    [InlineData("[sk\u200Bip ci] x", "TP-1: (skip ci) x")]
    [InlineData("***NO_CI*** x", "TP-1: ***NO CI*** x")]
    [InlineData("******no_ci****** x", "TP-1: ******no ci****** x")]
    [InlineData("Skip-Checks : TRUE", "TP-1: Skip- Checks : TRUE")]
    [InlineData("Fixes ABC-12", "TP-1: Fixes ABC- 12")]
    [InlineData("closes: ABC-12, DEF-3 and GH-4", "TP-1: closes: ABC- 12, DEF- 3 and GH- 4")]
    [InlineData("Fixes TP-1 and TP-12", "TP-1: Fixes TP-1 and TP- 12")]
    [InlineData("Implement ABC-12 in the hotfix", "TP-1: Implement ABC- 12 in the hotfix")]
    [InlineData("Follow up of ABC-12", "TP-1: Follow up of ABC-12")]
    [InlineData("Read SHA-256 [optional] a[skip]", "TP-1: Read SHA-256 [optional] a[skip]")]
    public void CommandsForTheHostAreBrokenInTheSubject(string title, string expected)
    {
        var subject = CommitSubject.Create("TP-1", title).Value;

        Assert.Equal(expected, subject.Value);
        Assert.Equal(subject, CommitSubject.FromStored(subject.Value).Value);
        Assert.Equal(expected, CommitSubject.BreakHostCommands(expected, "TP-1"));
    }

    [Fact]
    public void AKeyThatAHostReadsAsItsOwnIssueIsBroken()
    {
        var subject = CommitSubject.Create("GH-12", "Fix login").Value;

        Assert.Equal("GH- 12: Fix login", subject.Value);
        Assert.Equal(subject, CommitSubject.FromStored(subject.Value).Value);
    }

    [Theory]
    [InlineData("Fixes #12", "TP-1: Fixes # 12")]
    [InlineData("closes GH-7 for @ana", "TP-1: closes GH- 7 for @ ana")]
    [InlineData("fix https://github.com/o/r/issues/1", "TP-1: fix https:// github.com/o/r/issues/1")]
    [InlineData("See !5", "TP-1: See ! 5")]
    [InlineData("Use C# and a#b", "TP-1: Use C# and a#b")]
    public void AGitHostFindsNoReferenceInTheTitle(string title, string expected)
    {
        var subject = CommitSubject.Create("TP-1", title).Value;

        Assert.Equal(expected, subject.Value);
        Assert.Equal(subject, CommitSubject.FromStored(subject.Value).Value);
    }
}
