using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemAttachmentTests
{
    private const long Max = 1_000;

    [Fact]
    public void AddAttachmentStoresMetadata()
    {
        var task = TaskTestData.NewTask();
        var uploader = UserId.New();

        var result = task.AddAttachment(AttachmentId.New(), "spec.pdf", "application/pdf", 500, Max, "blobs/1", uploader, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        var attachment = Assert.Single(task.Attachments);
        Assert.Same(attachment, result.Value);
        Assert.Equal("spec.pdf", attachment.FileName);
        Assert.Equal("application/pdf", attachment.ContentType);
        Assert.Equal(500, attachment.SizeBytes);
        Assert.Equal("blobs/1", attachment.StorageKey);
        Assert.Equal(uploader, attachment.UploadedBy);
        Assert.Equal(TaskTestData.Later, attachment.UploadedAt);
    }

    [Fact]
    public void AddAttachmentAtExactlyMaxSizeSucceeds()
    {
        var task = TaskTestData.NewTask();

        var result = task.AddAttachment(AttachmentId.New(), "a.txt", "text/plain", Max, Max, "k", UserId.New(), TaskTestData.Now);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void AddAttachmentAboveMaxSizeFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.AddAttachment(AttachmentId.New(), "a.txt", "text/plain", Max + 1, Max, "k", UserId.New(), TaskTestData.Now);

        Assert.Equal(TaskErrors.AttachmentTooLarge, result.Error);
        Assert.Empty(task.Attachments);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void AddAttachmentWithNonPositiveSizeFails(long size)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddAttachment(AttachmentId.New(), "a.txt", "text/plain", size, Max, "k", UserId.New(), TaskTestData.Now);

        Assert.Equal(TaskErrors.AttachmentInvalid, result.Error);
        Assert.Empty(task.Attachments);
    }

    [Theory]
    [InlineData(null, "text/plain", "k")]
    [InlineData("  ", "text/plain", "k")]
    [InlineData("a.txt", null, "k")]
    [InlineData("a.txt", "", "k")]
    [InlineData("a.txt", "text/plain", null)]
    [InlineData("a.txt", "text/plain", " ")]
    public void AddAttachmentWithMissingMetadataFails(string? fileName, string? contentType, string? storageKey)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddAttachment(AttachmentId.New(), fileName, contentType, 10, Max, storageKey, UserId.New(), TaskTestData.Now);

        Assert.Equal(TaskErrors.AttachmentInvalid, result.Error);
        Assert.Empty(task.Attachments);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddAttachmentWithNonPositiveMaxThrows(long max)
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => task.AddAttachment(AttachmentId.New(), "a.txt", "text/plain", 1, max, "k", UserId.New(), TaskTestData.Now));
    }
}
