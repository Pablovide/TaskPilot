using TaskPilot.Domain.Tasks.Commands;

namespace TaskPilot.Domain.Tests.Tasks.Commands;

public class AttachmentFileNameTests
{
    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("  report.pdf  ", "report.pdf")]
    [InlineData("résumé 2026.pdf", "résumé 2026.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("C:\\Users\\me\\doc.txt", "doc.txt")]
    [InlineData("a/b\\c/d.txt", "d.txt")]
    [InlineData("we\r\nird\0name\t.txt", "weirdname.txt")]
    [InlineData("say \"hi\";x.txt", "say \"hi\";x.txt")]
    [InlineData(".hidden", ".hidden")]
    public void CleansTheNameForDisplay(string input, string expected)
    {
        Assert.Equal(expected, AttachmentFileName.Sanitise(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t")]
    [InlineData("dir/")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData("a/..")]
    public void NothingUsableIsNull(string? input)
    {
        Assert.Null(AttachmentFileName.Sanitise(input));
    }

    [Fact]
    public void ExactlyTheMaximumIsKept()
    {
        var name = new string('a', 251) + ".txt";

        Assert.Equal(255, name.Length);
        Assert.Equal(name, AttachmentFileName.Sanitise(name));
    }

    [Fact]
    public void ALongNameIsCutKeepingTheExtension()
    {
        var result = AttachmentFileName.Sanitise(new string('a', 400) + ".pdf");

        Assert.Equal(255, result!.Length);
        Assert.EndsWith(".pdf", result, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongNameWithoutAnExtensionIsCut()
    {
        Assert.Equal(255, AttachmentFileName.Sanitise(new string('a', 400))!.Length);
    }

    [Fact]
    public void AnAbsurdExtensionIsNotKept()
    {
        var result = AttachmentFileName.Sanitise("a." + new string('b', 400));

        Assert.Equal(255, result!.Length);
    }

    [Fact]
    public void ACutNeverSplitsASurrogatePair()
    {
        var result = AttachmentFileName.Sanitise(new string('a', 254) + "\U0001F600" + "x.txt");

        Assert.False(char.IsHighSurrogate(result![^1]));
        Assert.True(result!.Length <= 255);
        Assert.EndsWith(".txt", result, StringComparison.Ordinal);
    }
}
