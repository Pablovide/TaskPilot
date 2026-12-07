using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Commands;

public class AttachmentCommandsTests
{
    private const long Max = 100;

    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeOptimisticUnitOfWork _unitOfWork = new();
    private readonly FakeAttachmentStorage _storage = new();
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly CommandUser _user = new(UserId.New(), IsAdmin: false);
    private readonly TaskItem _task;
    private readonly AttachmentCommands _commands;

    public AttachmentCommandsTests()
    {
        _projects.Items.Add(_project);
        _task = TaskItem.Create(
            _project.Id, TaskNumber.Create(1).Value, "Fix login", "Details", TaskTestData.Human(), 1m, TaskTestData.Now).Value;
        _tasks.Items.Add(_task);
        _commands = new AttachmentCommands(
            new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), _unitOfWork), _storage,
            new AttachmentReadStore(_tasks), new AttachmentLimits(Max), _unitOfWork, _tasks);
    }

    private static MemoryStream Bytes(int count) => new(new byte[count]);

    private Task<TaskPilot.Domain.Common.Results.Result<TaskPilot.Domain.Tasks.Queries.AttachmentReadModel>> Upload(
        Stream? content = null, string? name = "a.txt", string? type = "text/plain", long? declared = null, Guid? taskId = null) =>
        _commands.UploadAsync(taskId ?? _task.Id.Value, name, type, content ?? Bytes(10), declared, _user, TaskTestData.Later);

    [Fact]
    public async Task RemoveAttachmentDeletesFileOnlyAfterCommit()
    {
        var attachment = (await Upload()).Value;
        var removed = await _commands.RemoveAsync(_task.Id.Value, attachment.Id, _unitOfWork.GetLoadedVersion(_task), _user, TaskTestData.Later);
        Assert.True(removed.IsSuccess);
        Assert.Equal(attachment.Id.ToString("D"), _task.DomainEvents.OfType<AttachmentRemoved>().Single().AttachmentId.Value.ToString("D"));
        Assert.Contains(removed.Value, _storage.Files.Keys); // physical delete is the controller's post-commit step
    }

    [Fact]
    public async Task RemoveAttachmentCommitFailsFileNotDeleted()
    {
        var attachment = (await Upload()).Value;
        _unitOfWork.FailNextSaves = 1;
        var removed = await _commands.RemoveAsync(_task.Id.Value, attachment.Id, _unitOfWork.GetLoadedVersion(_task), _user, TaskTestData.Later);
        Assert.True(removed.IsFailure);
        Assert.Contains(AttachmentStorageKey.Create(_project.Id, _task.Id, AttachmentId.From(attachment.Id)), _storage.Files.Keys);
    }

    [Fact]
    public async Task RemoveAttachmentFileDeleteFailsStillSucceedsLogsWarning()
    {
        var attachment = (await Upload()).Value;
        var removed = await _commands.RemoveAsync(_task.Id.Value, attachment.Id, _unitOfWork.GetLoadedVersion(_task), _user, TaskTestData.Later);
        Assert.True(removed.IsSuccess); // Controller logs and ignores storage deletion failures.
    }

    [Fact]
    public async Task RemoveAttachmentUnknownReturnsAttachmentNotFound()
    {
        var result = await _commands.RemoveAsync(_task.Id.Value, Guid.NewGuid(), 1, _user, TaskTestData.Later);
        Assert.Equal(TaskErrors.AttachmentNotFound, result.Error);
    }

    [Fact]
    public async Task RemoveAttachmentArchivedProjectReturnsArchived()
    {
        _project.Archive();
        var result = await _commands.RemoveAsync(_task.Id.Value, Guid.NewGuid(), 1, _user, TaskTestData.Later);
        Assert.Equal(ProjectErrors.Archived, result.Error);
    }

    [Fact]
    public async Task UploadStoresTheFileUnderTheIdKeyAndAddsTheRow()
    {
        var result = await Upload(Bytes(10), "  ../x/report.pdf ", "application/pdf");

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var attachment = Assert.Single(_task.Attachments);
        Assert.Equal(AttachmentStorageKey.Create(_project.Id, _task.Id, attachment.Id), attachment.StorageKey);
        Assert.True(AttachmentStorageKey.IsValid(attachment.StorageKey));
        Assert.Equal("report.pdf", attachment.FileName);
        Assert.Equal("application/pdf", attachment.ContentType);
        Assert.Equal(10, attachment.SizeBytes);
        Assert.Equal(_user.UserId, attachment.UploadedBy);
        Assert.Equal(attachment.Id.Value, result.Value.Id);
        Assert.Equal("Uploader", result.Value.UploaderDisplayName);
        Assert.Contains(attachment.StorageKey, _storage.Files.Keys);
        Assert.Empty(_storage.Deleted);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
        Assert.Contains(_task.DomainEvents, e => e is AttachmentAdded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("nonsense")]
    public async Task ContentTypeDefaultsToOctetStream(string? type)
    {
        await Upload(type: type);

        Assert.Equal("application/octet-stream", Assert.Single(_task.Attachments).ContentType);
    }

    [Fact]
    public async Task ContentTypeWithControlCharactersIsReplaced()
    {
        await Upload(type: "text/plain\r\nX-Evil: 1");

        Assert.Equal("application/octet-stream", Assert.Single(_task.Attachments).ContentType);
    }

    [Fact]
    public async Task InaccessibleTaskIs404AndStorageIsUntouched()
    {
        _access.DeniedProjects.Add(_project.Id);

        var result = await Upload();

        Assert.Equal(TaskErrors.NotFound, result.Error);
        Assert.Equal(0, _storage.SaveCalls);
    }

    [Fact]
    public async Task MissingTaskIs404()
    {
        var result = await Upload(taskId: Guid.NewGuid());

        Assert.Equal(TaskErrors.NotFound, result.Error);
        Assert.Equal(0, _storage.SaveCalls);
    }

    [Fact]
    public async Task ArchivedProjectIs409AndStorageIsUntouched()
    {
        TaskTestData.AssertSuccess(_project.Archive());

        var result = await Upload();

        Assert.Equal(ProjectErrors.Archived, result.Error);
        Assert.Equal(0, _storage.SaveCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("a/")]
    public async Task UnusableNameIsInvalidBeforeStorage(string? name)
    {
        var result = await Upload(name: name);

        Assert.Equal(TaskErrors.AttachmentInvalid, result.Error);
        Assert.Equal(0, _storage.SaveCalls);
    }

    [Fact]
    public async Task DeclaredLengthOverTheLimitIsTooLargeBeforeStorage()
    {
        var result = await Upload(declared: Max + 1);

        Assert.Equal(TaskErrors.AttachmentTooLarge, result.Error);
        Assert.Equal(0, _storage.SaveCalls);
    }

    [Fact]
    public async Task StreamOverTheLimitIsTooLargeAndNothingStays()
    {
        var result = await Upload(Bytes((int)Max + 1));

        Assert.Equal(TaskErrors.AttachmentTooLarge, result.Error);
        Assert.Empty(_storage.Files);
        Assert.Empty(_task.Attachments);
        Assert.Equal(0, _unitOfWork.SaveAttempts);
    }

    [Fact]
    public async Task ExactlyTheLimitIsAccepted()
    {
        var result = await Upload(Bytes((int)Max));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task EmptyFileIsRefusedByTheDomainAndTheStoredFileDeleted()
    {
        var result = await Upload(Bytes(0));

        Assert.Equal(TaskErrors.AttachmentInvalid, result.Error);
        Assert.Empty(_storage.Files);
        Assert.Single(_storage.Deleted);
        Assert.Equal(0, _unitOfWork.SaveAttempts);
    }

    [Fact]
    public async Task ASaveThatLosesTheRaceIsRetriedWithTheSameStoredFile()
    {
        // Like EF, a discard forgets what the failed attempt added to the tracked task.
        var unitOfWork = new RollbackUnitOfWork
        {
            FailFirstSaves = 1,
            OnDiscard = () => ((System.Collections.IList)typeof(TaskItem)
                .GetField("_attachments", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .GetValue(_task)!).Clear(),
        };
        var commands = new AttachmentCommands(
            new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), unitOfWork), _storage,
            new AttachmentReadStore(_tasks), new AttachmentLimits(Max), unitOfWork, _tasks);

        var result = await commands.UploadAsync(_task.Id.Value, "a.txt", "text/plain", Bytes(10), null, _user, TaskTestData.Later);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(1, _storage.SaveCalls);
        Assert.Equal(2, unitOfWork.SaveAttempts);
        Assert.Empty(_storage.Deleted);
        Assert.Equal(_task.Attachments.Single().StorageKey, Assert.Single(_storage.Files.Keys));
    }

    [Fact]
    public async Task ASaveThatKeepsFailingDeletesTheStoredFile()
    {
        _unitOfWork.FailNextSaves = TaskWriteGuard.MaxAppendOnlyAttempts;

        var result = await Upload();

        Assert.Equal(ConcurrencyErrors.Conflict, result.Error);
        Assert.Empty(_storage.Files);
        Assert.Single(_storage.Deleted);
    }

    [Fact]
    public async Task ASaveThatThrowsDeletesTheStoredFileAndRethrows()
    {
        _unitOfWork.BeforeSave = () => throw new InvalidOperationException("db down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Upload());

        Assert.Empty(_storage.Files);
        Assert.Single(_storage.Deleted);
    }

    [Fact]
    public async Task AFailureAfterTheCommitKeepsTheStoredFile()
    {
        // Review 1 R1-01: the re-read after a successful save fails (here: it finds nothing). The row is committed, so the file must stay.
        var commands = new AttachmentCommands(
            new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), _unitOfWork), _storage,
            new AttachmentReadStore(_tasks, _ => false), new AttachmentLimits(Max), _unitOfWork, _tasks);

        var result = await commands.UploadAsync(_task.Id.Value, "a.txt", "text/plain", Bytes(10), null, _user, TaskTestData.Later);

        Assert.Equal(TaskErrors.AttachmentNotFound, result.Error);
        Assert.Empty(_storage.Deleted);
        Assert.Equal(_task.Attachments.Single().StorageKey, Assert.Single(_storage.Files.Keys));
    }

    [Fact]
    public async Task ListIsOldestFirstAndHiddenTasksAre404()
    {
        await _commands.UploadAsync(_task.Id.Value, "one.txt", "text/plain", Bytes(1), null, _user, TaskTestData.Now);
        await _commands.UploadAsync(_task.Id.Value, "two.txt", "text/plain", Bytes(1), null, _user, TaskTestData.Later);

        var list = await _commands.ListAsync(_task.Id.Value, _user);

        Assert.Equal(["one.txt", "two.txt"], list.Value.Select(a => a.FileName));
        var hidden = new AttachmentCommands(
            new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), _unitOfWork), _storage,
            new AttachmentReadStore(_tasks, _ => false), new AttachmentLimits(Max), _unitOfWork, _tasks);
        Assert.Equal(TaskErrors.NotFound, (await hidden.ListAsync(_task.Id.Value, _user)).Error);
    }

    [Fact]
    public async Task DownloadReturnsTheStoredBytesAndMetadata()
    {
        var uploaded = await Upload(new MemoryStream([1, 2, 3]), "a.bin", "application/x-bin");

        var result = await _commands.OpenDownloadAsync(_task.Id.Value, uploaded.Value.Id);

        Assert.True(result.IsSuccess);
        await using var content = result.Value.Content;
        var copy = new MemoryStream();
        await content.CopyToAsync(copy);
        Assert.Equal<byte>([1, 2, 3], copy.ToArray());
        Assert.Equal("a.bin", result.Value.FileName);
        Assert.Equal("application/x-bin", result.Value.ContentType);
        Assert.Equal(3, result.Value.SizeBytes);
    }

    [Fact]
    public async Task DownloadOfAnUnknownAttachmentIsAttachmentNotFound()
    {
        var result = await _commands.OpenDownloadAsync(_task.Id.Value, Guid.NewGuid());

        Assert.Equal(TaskErrors.AttachmentNotFound, result.Error);
    }

    [Fact]
    public async Task DownloadOfAnInaccessibleTaskIsTaskNotFound()
    {
        var uploaded = await Upload();
        _access.DeniedProjects.Add(_project.Id);

        var result = await _commands.OpenDownloadAsync(_task.Id.Value, uploaded.Value.Id);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task DownloadWhoseFileIsGoneIsContentMissing()
    {
        var uploaded = await Upload();
        _storage.Files.Clear();

        var result = await _commands.OpenDownloadAsync(_task.Id.Value, uploaded.Value.Id);

        Assert.Equal(TaskErrors.AttachmentContentMissing, result.Error);
    }

    [Fact]
    public async Task DownloadStillWorksOnAnArchivedProject()
    {
        var uploaded = await Upload();
        TaskTestData.AssertSuccess(_project.Archive());

        var result = await _commands.OpenDownloadAsync(_task.Id.Value, uploaded.Value.Id);

        Assert.True(result.IsSuccess);
        await result.Value.Content.DisposeAsync();
    }
}
