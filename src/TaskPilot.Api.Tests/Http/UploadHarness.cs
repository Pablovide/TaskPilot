using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskPilot.Api.Controllers.Tasks;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Attachments;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Http;

/// <summary>
/// A real <see cref="AttachmentsController"/> over the real attachment service, the real local-file storage (temp folder) and
/// in-memory ports, driven through a <see cref="DefaultHttpContext"/> (the test project has no TestServer). One project, one task.
/// </summary>
internal sealed class UploadHarness : IDisposable
{
    public const long Max = 1000;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "tp-upload-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, DateTimeOffset.UnixEpoch).Value;
    private readonly AllowAll _access = new();
    private readonly Uow _uow = new();

    public UploadHarness()
    {
        Task = TaskItem.Create(_project.Id, TaskNumber.Create(1).Value, "Fix", "d", Actor.Human(UserId.New()), 1m, DateTimeOffset.UnixEpoch).Value;
        Storage = new LocalFileAttachmentStorage(Options.Create(new AttachmentOptions { RootPath = _root, MaxSizeBytes = Max }));
        ControllerStorage = new ControllerStorageAdapter(Storage);
        var tasks = new Tasks(Task);
        var guard = new TaskWriteGuard(new ProjectAccessGuard(new Projects(_project), tasks, _access), _uow);
        var limits = new AttachmentLimits(Max);
        Limits = limits;
        Controller = new AttachmentsController(
            new AttachmentCommands(guard, Storage, new Reads(Task), limits, _uow, tasks),
            new FakeCurrentUser(UserId.New(), Role.Member),
            TimeProvider.System,
            ControllerLogger,
            ControllerStorage)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = NewHttp() },
        };
    }

    public TaskItem Task { get; }

    public LocalFileAttachmentStorage Storage { get; }

    public ControllerStorageAdapter ControllerStorage { get; }

    public RecordingControllerLogger ControllerLogger { get; } = new();

    public AttachmentLimits Limits { get; }

    public AttachmentsController Controller { get; }

    public bool AccessAllowed { get => _access.Allowed; set => _access.Allowed = value; }

    public long Version { get => _uow.Version; set => _uow.Version = value; }

    public HttpContext Http => Controller.HttpContext;

    public static DefaultHttpContext NewHttp()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(new AttachmentLimits(Max)).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    public int StoredFileCount() =>
        Directory.Exists(_root) ? Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Count() : 0;

    /// <summary>Sets the request to a multipart body with the given parts (name, file name or null, content).</summary>
    public void SetMultipart(params (string Name, string? FileName, byte[] Content)[] parts)
    {
        const string boundary = "XBOUNDARYX";
        var body = new MemoryStream();
        foreach (var (name, fileName, content) in parts)
        {
            var header = $"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"" +
                (fileName is null ? string.Empty : $"; filename=\"{fileName}\"") + "\r\nContent-Type: text/plain\r\n\r\n";
            body.Write(Encoding.UTF8.GetBytes(header));
            body.Write(content);
            body.Write("\r\n"u8);
        }

        body.Write(Encoding.UTF8.GetBytes($"--{boundary}--\r\n"));
        body.Position = 0;
        Http.Request.ContentType = $"multipart/form-data; boundary={boundary}";
        Http.Request.Body = body;
        Http.Request.ContentLength = body.Length;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    internal sealed class ControllerStorageAdapter(IAttachmentStorage inner) : IAttachmentStorage
    {
        public bool FailDeletes { get; set; }
        public Task<StoredAttachment> SaveAsync(ProjectId projectId, TaskItemId taskId, AttachmentId attachmentId, Stream content, long maxBytes, CancellationToken cancellationToken = default) => inner.SaveAsync(projectId, taskId, attachmentId, content, maxBytes, cancellationToken);
        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default) => inner.OpenReadAsync(storageKey, cancellationToken);
        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default) => FailDeletes ? System.Threading.Tasks.Task.FromException(new IOException("delete failed")) : inner.DeleteAsync(storageKey, cancellationToken);
        public Task<IReadOnlyList<StoredAttachmentKey>> ListKeysAsync(CancellationToken cancellationToken = default) => inner.ListKeysAsync(cancellationToken);
    }

    internal sealed class RecordingControllerLogger : ILogger<AttachmentsController>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }

    private sealed class AllowAll : IProjectAccessService
    {
        public bool Allowed { get; set; } = true;
        public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.FromResult(Allowed);

        public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(Allowed);
    }

    private sealed class Projects(Project project) : IProjectRepository
    {
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult<Project?>(project.Id == id ? project : null);

        public Task AddAsync(Project value, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Project value, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class Tasks(TaskItem task) : ITaskItemRepository
    {
        public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult<TaskItem?>(task.Id == id ? task : null);

        public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

        public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class Uow : IOptimisticUnitOfWork
    {
        public long Version { get; set; } = 1;
        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
            where TId : notnull => Version;

        public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
            where TId : notnull => System.Threading.Tasks.Task.FromResult(Result.Success());

        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.FromResult(Result.Success());

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.FromResult(1);

        public void DiscardChanges()
        {
        }
    }

    private sealed class Reads(TaskItem task) : ITaskReadStore
    {
        public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommentReadModel?> GetCommentAsync(Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AttachmentReadModel>?> ListAttachmentsAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<IReadOnlyList<AttachmentReadModel>?>(task.Attachments.Select(a => new AttachmentReadModel(
                a.Id.Value, taskId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedBy.Value, "Uploader", a.UploadedAt)).ToList());

        public async Task<AttachmentReadModel?> GetAttachmentAsync(Guid taskId, Guid attachmentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
            (await ListAttachmentsAsync(taskId, userId, isAdmin, cancellationToken))!.FirstOrDefault(a => a.Id == attachmentId);
    }
}
