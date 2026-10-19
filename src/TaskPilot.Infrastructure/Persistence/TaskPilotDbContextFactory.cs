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
        "Server=localhost,1433;Database=TaskPilot;User Id=sa;TrustServerCertificate=True";

    public TaskPilotDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__TaskPilot")
            ?? DefaultConnectionString;
        var options = new DbContextOptionsBuilder<TaskPilotDbContext>().UseSqlServer(connectionString).Options;
        return new TaskPilotDbContext(options);
    }
}
