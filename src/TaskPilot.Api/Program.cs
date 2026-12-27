using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.OpenApi;
using TaskPilot.Api.Auth;
using TaskPilot.Api;
using TaskPilot.Api.Health;
using TaskPilot.Api.Hosting;
using TaskPilot.Api.Http;
using Microsoft.Extensions.Options;
using TaskPilot.Domain;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Infrastructure;
using TaskPilot.Infrastructure.Ai.ClaudeCode;
using TaskPilot.Infrastructure.Attachments;
using TaskPilot.Infrastructure.Git;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ValidationProblemFactory.Create)
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHostedService<AttachmentOrphanCleanup>();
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
    })
    // The upload action streams its multipart body itself (no model binding), so the contract's multipart request body is declared here.
    .AddOperationTransformer((operation, context, _) =>
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<MultipartFileBodyAttribute>().FirstOrDefault() is { } body)
        {
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["multipart/form-data"] = new()
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Object,
                            Required = new HashSet<string> { body.PartName },
                            Properties = new Dictionary<string, IOpenApiSchema>
                            {
                                [body.PartName] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
                            },
                        },
                    },
                },
            };
        }

        return Task.CompletedTask;
    }));
builder.Services.AddDomain();
builder.Services.AddAnalystApiOptions(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
// The one reader of Attachments:MaxSizeBytes for the upload: the attachment service, the multipart reader and the request limit all take it from here (C12).
builder.Services.AddSingleton(provider =>
    new AttachmentLimits(provider.GetRequiredService<IOptions<AttachmentOptions>>().Value.MaxSizeBytes));
builder.Services.AddTaskPilotAuth(builder.Configuration);
// Behind the Next rewrite the socket peer is the web container; trust X-Forwarded-For from private networks only (one hop) so the
// rate limiter partitions by the real client address and a public client cannot spoof it.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("127.0.0.0/8"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("::1/128"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("fc00::/7"));
});
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// ADR 0148: one startup line saying whether the Claude Code CLI can run here; never fails startup.
await app.Services.LogClaudeCodeCliAsync();
app.Services.WarnAboutGitTestHosts();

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

app.UseForwardedHeaders();

app.UseHttpsRedirection();

app.UseTaskPilotAuth();

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();
