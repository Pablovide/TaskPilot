using TaskPilot.Infrastructure.Git.Context;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Context;

public sealed class RepositoryExclusionsTests
{
    [Theory]
    [InlineData("node_modules/a.js")]
    [InlineData("a/bin/b.cs")]
    [InlineData("a/OBJ/b.cs")]
    [InlineData("dist/a.js")]
    [InlineData("build/a.js")]
    [InlineData(".git/config")]
    [InlineData("go/vendor/a.go")]
    [InlineData(".env/a.txt")]
    [InlineData("jquery.min.js")]
    [InlineData("package-lock.json")]
    [InlineData("npm-shrinkwrap.json")]
    [InlineData("yarn.lock")]
    [InlineData("pnpm-lock.yaml")]
    [InlineData("packages.lock.json")]
    [InlineData("cargo.lock")]
    [InlineData("poetry.lock")]
    [InlineData("Gemfile.lock")]
    [InlineData("composer.lock")]
    [InlineData("go.sum")]
    [InlineData(".env")]
    [InlineData(".env.example")]
    [InlineData(".envrc")]
    [InlineData("docker/local.env")]
    [InlineData("cert.pem")]
    [InlineData("server.KEY")]
    [InlineData("cert.pfx")]
    [InlineData("cert.p12")]
    [InlineData("id_rsa")]
    [InlineData("keys/id_rsa.pub")]
    [InlineData("id_ecdsa")]
    [InlineData("appsettings.Production.json")]
    [InlineData("APPSETTINGS.production.local.json")]
    [InlineData("app.secrets.yaml")]
    [InlineData("secrets.json")]
    [InlineData("config/secrets.toml")]
    [InlineData("Secrets.ENV.local")]
    [InlineData("credentials")]
    [InlineData("config/Credentials.json")]
    [InlineData("client_secret.json")]
    [InlineData("client_secret_123.apps.example.json")]
    [InlineData("service-account.json")]
    [InlineData("service-account-prod.JSON")]
    [InlineData("kubeconfig")]
    [InlineData(".pgpass")]
    [InlineData(".git-credentials")]
    [InlineData(".aws/credentials")]
    [InlineData(".aws/config")]
    [InlineData(".docker/config.json")]
    [InlineData(".kube/config")]
    [InlineData("home/.ssh/config")]
    [InlineData(".GnuPG/pubring.kbx")]
    [InlineData(".netrc")]
    [InlineData("terraform.tfstate")]
    [InlineData("prod.tfvars")]
    [InlineData("logo.png")]
    [InlineData("lib.DLL")]
    [InlineData("data.sqlite")]
    [InlineData("font.woff2")]
    public void Excluded(string path) => Assert.True(RepositoryExclusions.IsExcludedPath(path));

    [Theory]
    [InlineData("src/Program.cs")]
    [InlineData("README.md")]
    [InlineData("build")]
    [InlineData("scripts/build.sh")]
    [InlineData("src/binary/a.cs")]
    [InlineData("src/objects/a.cs")]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    [InlineData("src/environment.ts")]
    [InlineData("src/KeyService.cs")]
    [InlineData("src/CredentialsService.cs")]
    [InlineData("docker/compose.yml")]
    [InlineData("docs/service-account.md")]
    [InlineData("client_secrets_rotation.md")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData("src/Secrets/AesGcmSecretProtector.cs")]
    [InlineData("min.js")]
    [InlineData("icon.svg")]
    [InlineData("deadlock.md")]
    [InlineData("Dockerfile")]
    public void Kept(string path) => Assert.False(RepositoryExclusions.IsExcludedPath(path));

    [Fact]
    public void AFileIsTooLargeAboveOneMebibyte()
    {
        Assert.False(RepositoryExclusions.IsTooLarge(1024 * 1024));
        Assert.True(RepositoryExclusions.IsTooLarge((1024 * 1024) + 1));
    }

    [Fact]
    public void ANulByteInTheFirstEightKibibytesMeansBinary()
    {
        var bytes = Enumerable.Repeat((byte)'a', 9000).ToArray();
        Assert.False(RepositoryExclusions.LooksBinary(bytes));

        bytes[8192] = 0;
        Assert.False(RepositoryExclusions.LooksBinary(bytes));

        bytes[8191] = 0;
        Assert.True(RepositoryExclusions.LooksBinary(bytes));
        Assert.False(RepositoryExclusions.LooksBinary([]));
    }
}

public sealed class RepositoryRankingTests
{
    [Theory]
    [InlineData("RepositoryUrl", "repository url")]
    [InlineData("taskId", "task id")]
    [InlineData("HTTPServer_v2-api", "http server v2 api")]
    [InlineData("src/web-app/user_profile.tsx", "src web app user profile tsx")]
    [InlineData("Fix the SYNC!", "fix the sync")]
    [InlineData("  ", "")]
    public void IdentifiersAreSplitIntoLowerCaseWords(string text, string expected) =>
        Assert.Equal(expected, string.Join(' ', RepositoryRanking.Words(text)));

    [Fact]
    public void WordsMatchWholeNotAsParts()
    {
        var ranking = new RepositoryRanking("log", []);

        Assert.Equal(0, ranking.ScorePath("src/Catalog.cs"));
        Assert.Equal(0, ranking.ScoreContent("catalog dialog"));
        Assert.True(ranking.ScorePath("src/AuditLog.cs") > 0);
    }

    [Fact]
    public void ALowerCaseQueryMatchesAnUnsplitName() =>
        Assert.True(new RepositoryRanking("dbcontext", []).ScorePath("src/DbContext.cs") > 0);

    [Fact]
    public void ContentCountsEachWordOnce() =>
        Assert.Equal(2, new RepositoryRanking("order payment refund a", []).ScoreContent("order order orders Payment"));

    [Fact]
    public void AHintIsAFileOrAFolderMatchedExactly()
    {
        var ranking = new RepositoryRanking("zzz", ["./src/Orders/", "docs/a.md"]);

        Assert.True(ranking.ScorePath("src/Orders/a.cs") > 0);
        Assert.True(ranking.ScorePath("docs/a.md") > 0);
        Assert.Equal(0, ranking.ScorePath("src/OrdersOld/a.cs"));
        Assert.Equal(0, ranking.ScorePath("src/orders/a.cs"));
    }
}

public sealed class RepositoryTreeRendererTests
{
    [Fact]
    public void EntriesAreInOrdinalOrderAndIndented() =>
        Assert.Equal(
            "B.txt\na/\n  c/\n    d.txt\n  e.txt\nb.txt\n",
            RepositoryTreeRenderer.Render(["b.txt", "a/e.txt", "a/c/d.txt", "B.txt"]));

    [Fact]
    public void FoldersBeyondDepthFourAreCollapsedWithTheirFileCount() =>
        Assert.Equal(
            "a/\n  b/\n    c/\n      d/ (2 files)\n      shown.txt\n",
            RepositoryTreeRenderer.Render(["a/b/c/d/one.txt", "a/b/c/d/e/two.txt", "a/b/c/shown.txt"]));

    [Fact]
    public void AtMostTwoHundredEntriesAreListedTopLevelFirst()
    {
        var paths = Enumerable.Range(0, 150).Select(i => $"big/f{i:D3}")
            .Concat(Enumerable.Range(0, 100).Select(i => $"huge/f{i:D3}"))
            .Append("zlast.txt");

        var lines = RepositoryTreeRenderer.Render(paths).TrimEnd('\n').Split('\n');

        // 3 root entries and the 150 of "big"; "huge" does not fit in what is left and stays closed.
        Assert.Equal(153, lines.Length);
        Assert.Equal("huge/ (100 files)", lines[^2]);
        Assert.Equal("zlast.txt", lines[^1]);
    }

    [Fact]
    public void ARootWithTooManyEntriesIsCutWithACount()
    {
        var paths = Enumerable.Range(0, 205).Select(i => $"f{i:D3}").Append("zdir/a").Append("zdir/b");

        var lines = RepositoryTreeRenderer.Render(paths).TrimEnd('\n').Split('\n');

        Assert.Equal(RepositoryTreeRenderer.MaxEntries + 1, lines.Length);
        Assert.Equal("... (6 more entries, 7 files)", lines[^1]);
    }

    [Fact]
    public void NoFilesGiveNoLines() => Assert.Equal(string.Empty, RepositoryTreeRenderer.Render([]));
}
