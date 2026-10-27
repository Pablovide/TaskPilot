using TaskPilot.Domain;
using TaskPilot.Infrastructure;
using TaskPilot.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDomain();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<AgentRunConsumer>();

var host = builder.Build();
host.Run();
