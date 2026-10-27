using TaskPilot.Domain;
using TaskPilot.Infrastructure;
using TaskPilot.Worker;
using TaskPilot.Worker.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDomain();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<AgentRunConsumer>();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddCheck<RabbitMqHealthCheck>("rabbitmq");

var app = builder.Build();

app.MapHealthChecks("/health");

app.Run();
