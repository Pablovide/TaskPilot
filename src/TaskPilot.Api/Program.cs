using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Health;
using TaskPilot.Domain;
using TaskPilot.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(options =>
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "TaskPilot API";
        document.Info.Version = "v1";
        return Task.CompletedTask;
    })
    // A header parameter is declared only where the contract requires it (If-Match, X-Requested-With); MVC does not mark it required.
    .AddOperationTransformer((operation, _, _) =>
    {
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.In == ParameterLocation.Header)
            {
                parameter.Required = true;
            }
        }

        return Task.CompletedTask;
    }));
builder.Services.AddDomain();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddTaskPilotAuth(builder.Configuration);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// OpenAPI document at /openapi/v1.json and Swagger UI at /swagger. Development by default; set OpenApi:Expose=true elsewhere.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Expose"))
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "TaskPilot API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();

app.UseTaskPilotAuth();

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();
