using System.ComponentModel;
using System.Text.Json;
using CareLoop.EpicIntegration.Domain;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace CareLoop.EpicIntegration.Api;

/// <summary>
/// One answer shape for every tool: whether the patient has an Epic link, when the chart was read, whether that read is
/// stale, and the items. No Epic patient id and no name ever appears here.
/// </summary>
public sealed record ChartSlice<T>(bool Linked, DateTimeOffset? SyncedAt, bool Stale, IReadOnlyList<T> Items);

/// <summary>
/// The Epic FHIR MCP server for CareLoop's own agents (ADR 0013). Every tool is read-only and takes no arguments: the
/// patient comes from the verified session header the gateway or the calling service forwards, never from the model.
/// Tool descriptions are fixed strings reviewed for prompt injection; the Epic text they return is data, which the
/// calling agent screens before it reaches a model (call card <c>assistant-answer</c>).
/// </summary>
[McpServerToolType]
public sealed class EpicFhirTools(
    EpicIntegrationDb db, EpicSync sync, IHttpContextAccessor http, IOptions<EpicOptions> options, TimeProvider clock, ILogger<EpicFhirTools> logger)
{
    [McpServerTool(Name = "epic_conditions", Title = "Epic problem list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The signed-in patient's conditions from Epic: code, clinical status and onset date.")]
    public Task<ChartSlice<ConditionSummary>> ConditionsAsync(CancellationToken cancellationToken) =>
        SliceAsync("epic_conditions", s => s.Conditions, cancellationToken);

    [McpServerTool(Name = "epic_medications", Title = "Epic medication requests", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The signed-in patient's medication requests from Epic: medicine, status, date and dosage text.")]
    public Task<ChartSlice<MedicationSummary>> MedicationsAsync(CancellationToken cancellationToken) =>
        SliceAsync("epic_medications", s => s.Medications, cancellationToken);

    [McpServerTool(Name = "epic_vital_signs", Title = "Epic vital signs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The signed-in patient's latest blood pressure, weight, glucose and heart rate from Epic, one per measurement.")]
    public Task<ChartSlice<VitalSign>> VitalSignsAsync(CancellationToken cancellationToken) =>
        SliceAsync("epic_vital_signs", s => s.Vitals, cancellationToken);

    [McpServerTool(Name = "epic_allergies", Title = "Epic allergies", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The signed-in patient's allergies and intolerances from Epic: substance code, status and criticality.")]
    public Task<ChartSlice<AllergySummary>> AllergiesAsync(CancellationToken cancellationToken) =>
        SliceAsync("epic_allergies", s => s.Allergies, cancellationToken);

    private async Task<ChartSlice<T>> SliceAsync<T>(string tool, Func<FhirSummary, IReadOnlyList<T>> pick, CancellationToken cancellationToken)
    {
        var patientId = EpicMcp.PatientOf(http.HttpContext!);
        var link = await db.EpicLinks.FindAsync([patientId], cancellationToken);
        if (link is null)
        {
            logger.LogInformation("MCP tool {Tool}: no Epic link", tool);
            return new ChartSlice<T>(false, null, false, []);
        }

        var now = clock.GetUtcNow();
        var stored = await db.EpicSummaries.FindAsync([patientId], cancellationToken);
        var staleAfter = options.Value.StaleAfter;
        if (stored is null || now - stored.SyncedAt > staleAfter)
        {
            // Reading Epic again is still a read: the stored summary is a cache of the chart, nothing is written back to Epic.
            try
            {
                if (await sync.SyncAsync(patientId, cancellationToken) is { } fresh)
                {
                    stored = fresh.Summary;
                }
            }
            catch (Exception e) when (e is EpicUnavailableException or EpicUnauthorizedException or EpicReadException)
            {
                logger.LogWarning("MCP tool {Tool}: Epic read failed ({Reason}), answering from the stored summary", tool, e.GetType().Name);
            }

            await db.Entry(link).ReloadAsync(cancellationToken);
        }

        if (stored is null)
        {
            return new ChartSlice<T>(true, null, true, []);
        }

        var summary = JsonSerializer.Deserialize<FhirSummary>(stored.Payload, EpicSync.PayloadJson)!;
        var items = pick(summary);
        var stale = now - stored.SyncedAt > staleAfter || link.LastSyncFailedAt > stored.SyncedAt;
        logger.LogInformation("MCP tool {Tool} returned {Count} items, stale {Stale}", tool, items.Count, stale);
        return new ChartSlice<T>(true, stored.SyncedAt, stale, items);
    }
}

public static class EpicMcp
{
    /// <summary>The same header the gateway uses for every patient-scoped route (see the assistant service).</summary>
    public const string PatientHeader = "X-CareLoop-Patient-Id";
    public const string Path = "/mcp";
    public const string ToolPrefix = "epic_";

    public static IServiceCollection AddEpicMcp(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        // Stateless: every request carries its own patient header, so no session can outlive or swap the patient.
        services.AddMcpServer(o => o.ServerInfo = new() { Name = "careloop-epic-fhir", Version = "1.0.0" })
            .WithHttpTransport(o =>
            {
                o.Stateless = true;
                // Two servers share one registration: each path sees only its own tools and name (the options are built
                // fresh per request when this callback is set, so trimming them here touches no other request).
                o.ConfigureSessionOptions = (context, server, _) =>
                {
                    var connector = context.Request.Path.StartsWithSegments(CareLoopConnector.Path);
                    var prefix = connector ? CareLoopConnector.ToolPrefix : ToolPrefix;
                    var tools = server.ToolCollection ?? [];
                    foreach (var tool in tools.Where(t => !t.ProtocolTool.Name.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                    {
                        tools.Remove(tool);
                    }

                    if (connector)
                    {
                        server.ServerInfo = new() { Name = "careloop-connector", Version = "1.0.0" };
                    }

                    return Task.CompletedTask;
                };
            })
            .WithTools<EpicFhirTools>()
            .WithTools<CareLoopConnectorTools>();
        return services;
    }

    public static WebApplication MapEpicMcp(this WebApplication app)
    {
        app.MapMcp(Path).AddEndpointFilter(RequirePatient);
        return app;
    }

    public static Guid PatientOf(HttpContext context) => Guid.Parse(context.Request.Headers[PatientHeader]!);

    private static ValueTask<object?> RequirePatient(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        Guid.TryParse(context.HttpContext.Request.Headers[PatientHeader], out var id) && id != Guid.Empty
            ? next(context)
            : ValueTask.FromResult<object?>(TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized, title: "No patient session", detail: $"The caller must forward the verified patient id in {PatientHeader}."));
}
