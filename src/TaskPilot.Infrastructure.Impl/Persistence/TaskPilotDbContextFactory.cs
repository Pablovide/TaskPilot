using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TaskPilot.Infrastructure.Persistence;

/// <summary>
/// Design-time only: lets <c>dotnet ef</c> build the model without the Api host. Migration and script
/// generation never connect, so the default connection string carries no credentials.
/// </summary>
internal sealed class TaskPilotDbContextFactory : IDesignTimeDbContextFactory<TaskPilotDbContext>
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=taskpilot;Username=taskpilot";

    public TaskPilotDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__TaskPilot")
            ?? DefaultConnectionString;
        var options = new DbContextOptionsBuilder<TaskPilotDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(TaskPilotDbContext.MigrationsHistoryTable))
            .Options;
        return new TaskPilotDbContext(options);
    }
}
