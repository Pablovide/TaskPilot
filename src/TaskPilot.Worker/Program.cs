using TaskPilot.Domain;
using TaskPilot.Domain.Agents.Analyst;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Pipeline;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Infrastructure;
using TaskPilot.Infrastructure.Ai.ClaudeCode;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Context;
using TaskPilot.Infrastructure.Git.Push;
using TaskPilot.Worker;
using TaskPilot.Worker.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDomain();
builder.Services.AddInfrastructure(builder.Configuration);
// 3.5b: the repository context for the agents reads the clones, which only the Worker has (ADR 0105, 0109).
builder.Services.AddRepositoryContext();
// 3.6: the agent runtime (executor, sweeper, options) and the Analyst handler with its embedded prompt templates (lead M3).
builder.Services.AddAgentWorker(builder.Configuration);
builder.Services.AddAnalystAgent(AgentWorkerServiceCollectionExtensions.BindAnalyst(builder.Configuration.GetSection("Agents:Analyst")));
builder.Services.AddPromptTemplates(typeof(AnalystRunHandler).Assembly);
// 3.8: the pipeline handler (planner, implementer, reviewer templates). Its options come from AddAgentWorker (Agents:Pipeline);
// it also needs ITaskMemoryProvider (3.7 WS1) and IRepositoryFileReader (3.8 WS3), registered by their modules.
builder.Services.AddPipelineAgent();
// Agents deliver to Git (ADR 0165, 0166): the two ports that build and push the commit; only the Worker has the clones.
builder.Services.AddDeliveryChangeBuilder();
builder.Services.AddRepositoryWriter();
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

// ADR 0148: one startup line saying whether the Claude Code CLI can run here; never fails startup.
await app.Services.LogClaudeCodeCliAsync();
app.Services.WarnAboutGitTestHosts();

app.MapHealthChecks("/health");

app.Run();
