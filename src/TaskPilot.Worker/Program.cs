using TaskPilot.Domain;
using TaskPilot.Infrastructure;
using TaskPilot.Infrastructure.Git.Context;
using TaskPilot.Worker;
using TaskPilot.Worker.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDomain();
builder.Services.AddInfrastructure(builder.Configuration);
// 3.5b: the repository context for the agents reads the clones, which only the Worker has (ADR 0105, 0109).
builder.Services.AddRepositoryContext();
// DECISION (3.5a phase 7, M16): AddDomain registers the Api's request services too (auth, attachments, ICurrentUser users...), which
// the Worker never resolves and cannot satisfy. Build-time validation is therefore off for the Worker, as it always was in practice
// (compose ran it as Production until review 1 R1-04 passed it the environment); scope validation stays on in Development.
builder.Host.UseDefaultServiceProvider((context, options) =>
{
    options.ValidateScopes = context.HostingEnvironment.IsDevelopment();
    options.ValidateOnBuild = false;
});
builder.Services.AddHostedService<AgentRunConsumer>();
builder.Services.AddHostedService<RepositorySyncConsumer>();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddCheck<RabbitMqHealthCheck>("rabbitmq");

var app = builder.Build();

app.MapHealthChecks("/health");

app.Run();
