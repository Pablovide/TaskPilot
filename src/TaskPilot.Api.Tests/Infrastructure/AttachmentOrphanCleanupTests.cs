using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskPilot.Api.Hosting;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Attachments;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class AttachmentOrphanCleanupTests
{
    [Fact]
    public async Task OrphanCleanupDeletesKeysWithoutRow()
    {
        using var f = new Fixture();
        var stored = await f.SaveAsync();
        f.MakeOld(stored.StorageKey);
        await f.CleanupAsync();
        Assert.Null(await f.Storage.OpenReadAsync(stored.StorageKey));
    }

    [Fact]
    public async Task OrphanCleanupKeepsKeysWithRow()
    {
        using var f = new Fixture();
        var stored = await f.SaveAsync();
        f.AddRow(stored.StorageKey);
        f.MakeOld(stored.StorageKey);
        await f.CleanupAsync();
        Assert.True(await f.ExistsAsync(stored.StorageKey));
    }

    [Fact]
    public async Task OrphanCleanupKeepsKeysYoungerThanTenMinutes()
    {
        using var f = new Fixture();
        var stored = await f.SaveAsync();
        await f.CleanupAsync();
        Assert.True(await f.ExistsAsync(stored.StorageKey));
    }

    [Fact]
    public async Task OrphanCleanupIsIdempotent()
    {
        using var f = new Fixture();
        var stored = await f.SaveAsync();
        f.MakeOld(stored.StorageKey);
        await f.CleanupAsync();
        await f.CleanupAsync();
        Assert.Null(await f.Storage.OpenReadAsync(stored.StorageKey));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "taskpilot-orphan-tests-" + Guid.NewGuid().ToString("N"));
        private readonly Repo _repo = new();
        private readonly Project _project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value,
            null, false, DateTimeOffset.UtcNow).Value;
        private readonly TaskItem _task;

        public Fixture()
        {
            Storage = new LocalFileAttachmentStorage(Options.Create(new AttachmentOptions { RootPath = _root }));
            _task = TaskItem.Create(_project.Id, TaskNumber.Create(1).Value, "task", null, Actor.Human(UserId.New()), 1,
                DateTimeOffset.UtcNow).Value;
            _repo.Task = _task;
        }

        public LocalFileAttachmentStorage Storage { get; }
        public Task<StoredAttachment> SaveAsync() => Storage.SaveAsync(_project.Id, _task.Id, AttachmentId.New(), new MemoryStream([1]), 20);
        public async Task<bool> ExistsAsync(string key)
        {
            await using var stream = await Storage.OpenReadAsync(key);
            return stream is not null;
        }
        public void AddRow(string key) => _task.AddAttachment(AttachmentId.New(), "a.txt", "text/plain", 1, 20, key, UserId.New(), DateTimeOffset.UtcNow);
        public void MakeOld(string key)
        {
            var path = Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-11));
        }
        public async Task CleanupAsync()
        {
            var services = new ServiceCollection().AddLogging();
            services.AddSingleton<IAttachmentStorage>(Storage);
            services.AddScoped<ITaskItemRepository>(_ => _repo);
            await using var provider = services.BuildServiceProvider();
            var service = new AttachmentOrphanCleanup(provider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<AttachmentOrphanCleanup>.Instance, TimeProvider.System);
            await service.StartAsync(CancellationToken.None);
        }
        public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
    }

    private sealed class Repo : ITaskItemRepository
    {
        public TaskItem? Task { get; set; }
        public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.FromResult(Task?.Id == id ? Task : null);
        public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
