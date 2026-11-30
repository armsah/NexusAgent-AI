using NexusAgent.Api.Agents;
using NexusAgent.Application.Agents;
using NexusAgent.Api.Health;
using NexusAgent.Api.Questions;
using NexusAgent.Api.Search;
using NexusAgent.Api.Documents;
using NexusAgent.Application;
using NexusAgent.Application.Workflows;
using NexusAgent.Api.Identity;
using NexusAgent.Domain.Common;
using NexusAgent.Infrastructure;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NexusAgent.Infrastructure.Persistence;


var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(
    NexusAgent.Api.Security.RequestSizePolicy.Configure);

builder.Services.AddOpenApi();
builder.Services.AddTrustedAuthentication(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter());
});
builder.Services.AddApplication();
builder.Services.AddInfrastructure(
    builder.Configuration);
builder.Services.AddSingleton<DevelopmentRequestIdentity>();

var authenticationConfigured =
    !string.IsNullOrWhiteSpace(
        builder.Configuration["Authentication:Authority"]) &&
    !string.IsNullOrWhiteSpace(
        builder.Configuration["Authentication:Audience"]);

var allowLocalDevelopment =
    builder.Environment.IsDevelopment() &&
    !authenticationConfigured;

builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<ResourceRequestIdentity>(services =>
{
    var context = services
        .GetRequiredService<IHttpContextAccessor>()
        .HttpContext
        ?? throw new InvalidOperationException(
            "Resource identity requires an HTTP request.");

    return ResourceRequestIdentity.Resolve(
        context,
        allowLocalDevelopment);
});

var enableDevelopmentAgents =
    allowLocalDevelopment &&
    builder.Configuration.GetValue<bool>(
        "Agents:EnableDevelopmentExecution");

if (enableDevelopmentAgents)
{
    builder.Services.AddScoped<
        IAgentAuthorizationPolicy,
        DevelopmentAgentAuthorizationPolicy>();
}

if (authenticationConfigured)
{
    builder.Services.AddScoped<
        IAgentAuthorizationPolicy,
        TrustedAgentAuthorizationPolicy>();
}

var app = builder.Build();

app.Use(NexusAgent.Api.Security.RequestSizePolicy.EnforceAsync);

app.UseAuthentication();

app.Use(async (context, next) =>
{
    if (allowLocalDevelopment &&
        context.Request.Path.StartsWithSegments("/api") &&
        context.Request.Headers.ContainsKey("Authorization"))
    {
        context.Response.StatusCode =
            StatusCodes.Status401Unauthorized;
        return;
    }

    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";

    await next(context);
});

app.UseAuthorization();

if (authenticationConfigured)
{
app.MapGet("/api/identity/me",
    (HttpContext context) =>
    {
        var identity = TrustedRequestIdentity.FromPrincipal(
            context.User);

        context.Response.Headers.CacheControl = "no-store";

        return identity is null
            ? Results.Unauthorized()
            : Results.Ok(identity);
    })
    .RequireAuthorization(
        TrustedAuthenticationExtensions.CallerPolicy);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (authenticationConfigured || allowLocalDevelopment)
{
    var resources = app.MapGroup("");

    if (authenticationConfigured)
    {
        resources.RequireAuthorization(
            TrustedAuthenticationExtensions.CallerPolicy);
    }

    resources.MapDocumentEndpoints();
    resources.MapDocumentSearchEndpoints();
    resources.MapGroundedQuestionEndpoints();
}

if (authenticationConfigured)
{
    app.MapMultiAgentEndpoints(trustedAuthentication: true);
    NexusAgent.Api.TrustedApprovalEndpoints
        .MapTrustedApprovalEndpoints(app);
}
else if (enableDevelopmentAgents)
{
    app.MapMultiAgentEndpoints();
}


app.MapNexusAgentHealthEndpoints();

if (authenticationConfigured || allowLocalDevelopment)
{
var workflows = app.MapGroup("/api/workflows");

if (authenticationConfigured)
{
    workflows.RequireAuthorization(
        TrustedAuthenticationExtensions.CallerPolicy);
}

workflows.MapPost(
    "/",
    async (
        CreateWorkflowRequest request,
        CreateWorkflowHandler handler,
        ResourceRequestIdentity identity,
        CancellationToken cancellationToken) =>
    {
        if (string.IsNullOrWhiteSpace(request.Request))
        {
            return Results.BadRequest(new
            {
                error = "Request is required."
            });
        }

        var command = new CreateWorkflowCommand(
            identity.RequesterId,
            identity.TenantId,
            request.Request);

        var workflow = await handler.HandleAsync(
            command,
            cancellationToken);

        return Results.Created(
            $"/api/workflows/{workflow.Id}",
            workflow);
    });


workflows.MapGet(
    "/{id:guid}",
    async (
        Guid id,
        GetWorkflowHandler handler,
        ResourceRequestIdentity identity,
        CancellationToken cancellationToken) =>
    {
        var workflow = await handler.HandleAsync(
                id,
                new WorkflowAccess(identity.TenantId, identity.RequesterId),
                cancellationToken);

        return workflow is null
            ? Results.NotFound()
            : Results.Ok(workflow);
    });

if (allowLocalDevelopment)
{
workflows.MapPost(
    "/{id:guid}/start",
    async (
        Guid id,
        StartWorkflowHandler handler,
        ResourceRequestIdentity identity,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var workflow = await handler.HandleAsync(
                id,
                new WorkflowAccess(identity.TenantId, identity.RequesterId),
                cancellationToken);

            return workflow is null
                ? Results.NotFound()
                : Results.Ok(workflow);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new
            {
                error = exception.Message
            });
        }
    });

workflows.MapPost(
    "/{id:guid}/complete",
    async (
        Guid id,
        CompleteWorkflowHandler handler,
        ResourceRequestIdentity identity,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var workflow = await handler.HandleAsync(
                id,
                new WorkflowAccess(identity.TenantId, identity.RequesterId),
                cancellationToken);

            return workflow is null
                ? Results.NotFound()
                : Results.Ok(workflow);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new
            {
                error = exception.Message
            });
        }
    });


}
}

if (allowLocalDevelopment)
{
    NexusAgent.Api.DashboardApprovalEndpoints.MapDashboardApprovalEndpoints(app);
}

app.Run();

public sealed record CreateWorkflowRequest(string Request);
public partial class Program;
