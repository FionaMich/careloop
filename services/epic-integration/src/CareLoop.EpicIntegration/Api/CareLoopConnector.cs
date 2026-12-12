using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CareLoop.EpicIntegration.Domain;
using CareLoop.EpicIntegration.Infrastructure;
using Hl7.Fhir.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using ModelContextProtocol.Server;

namespace CareLoop.EpicIntegration.Api;

public sealed class ConnectorOptions
{
    /// <summary>The gateway the Connector reads readings and cases through. Empty means those tools answer incomplete.</summary>
    public string? GatewayBaseUrl { get; set; }

    /// <summary>When true, the caller's bearer token must carry a <c>patient</c> claim equal to the Epic patient header.</summary>
    public bool RequirePatientClaim { get; set; }
}

/// <summary><see cref="Complete"/> is false when a source CareLoop reads (Epic, readings or care coordination) did not answer.</summary>
public sealed record ConnectorAnswer<T>(bool Linked, bool Complete, IReadOnlyList<T> Items);

public sealed record CareGapItem(string Rule, string Programme, string Measure, int WindowDays, DateOnly? LastMeasuredOn);

public sealed record LatestReading(string Kind, int? Systolic, int? Diastolic, decimal? Value, string Unit, DateTimeOffset RecordedAt);

public sealed record OpenReferral(Guid CaseId, string Code, DateTimeOffset OverdueSince, string Priority, bool Acknowledged);

/// <summary>Blood pressure is summarised on its systolic value; the latest reading tool carries both.</summary>
public sealed record ReadingTrend(string Kind, int Count, decimal? Lowest, decimal? Highest, decimal? Latest);

public sealed record BetweenVisitSummary(int Days, IReadOnlyList<ReadingTrend> Readings, int OpenAlerts, int OpenCases, int OpenReferrals, int CareGaps);

public sealed record BetweenVisitAnswer(bool Linked, bool Complete, BetweenVisitSummary? Summary);

/// <summary>
/// The CareLoop Connector: CareLoop's own tools for Epic's AI assistants (Agent Factory Connectors, ADR 0016). Every
/// tool is read-only and takes no arguments. The patient is the Epic chart the assistant has open, sent in
/// <see cref="CareLoopConnector.EpicPatientHeader"/> and mapped to a CareLoop patient through the SMART link; answers
/// carry codes, numbers and opaque case ids only, never a name or an identifier from either system. No model runs here.
/// </summary>
[McpServerToolType]
public sealed class CareLoopConnectorTools(
    EpicIntegrationDb db, EpicSync sync, CareLoopUpstream upstream, ITerminology terminology, IHttpContextAccessor http, TimeProvider clock,
    ILogger<CareLoopConnectorTools> logger)
{
    public const int Days = 30;

    [McpServerTool(Name = "careloop_care_gaps", Title = "CareLoop care gaps", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Chronic-care measurements overdue for this patient under CareLoop's clinician-set rules: rule, measure, window, last date.")]
    public async Task<ConnectorAnswer<CareGapItem>> CareGapsAsync(CancellationToken cancellationToken)
    {
        if (await PatientAsync(cancellationToken) is not { } patientId)
        {
            return Unlinked<CareGapItem>("careloop_care_gaps");
        }

        var gaps = await GapsAsync(patientId, cancellationToken);
        return Answer("careloop_care_gaps", gaps?.Select(g => new CareGapItem(
            g.Rule.Id, g.Rule.Programme, g.Rule.Measure, g.Rule.MaxAgeDays, g.LastMeasuredAt is { } at ? DateOnly.FromDateTime(at.UtcDateTime) : null)).ToList());
    }

    [McpServerTool(Name = "careloop_latest_readings", Title = "CareLoop latest home readings", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The latest home reading of each kind (blood pressure, weight, glucose, heart rate) from the last 30 days.")]
    public async Task<ConnectorAnswer<LatestReading>> LatestReadingsAsync(CancellationToken cancellationToken)
    {
        if (await PatientAsync(cancellationToken) is not { } patientId)
        {
            return Unlinked<LatestReading>("careloop_latest_readings");
        }

        var readings = await upstream.ReadingsAsync(patientId, clock.GetUtcNow().AddDays(-Days), cancellationToken);
        return Answer("careloop_latest_readings", readings?
            .GroupBy(r => r.Kind)
            .Select(g => g.MaxBy(r => r.RecordedAt)!)
            .OrderBy(r => r.Kind, StringComparer.Ordinal)
            .Select(r => new LatestReading(r.Kind, r.Systolic, r.Diastolic, r.Value, r.Unit, r.RecordedAt))
            .ToList());
    }

    [McpServerTool(Name = "careloop_open_referrals", Title = "CareLoop open referrals", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Referrals CareLoop is tracking as overdue on this patient's open cases: referral code, overdue since, case priority.")]
    public async Task<ConnectorAnswer<OpenReferral>> OpenReferralsAsync(CancellationToken cancellationToken)
    {
        if (await PatientAsync(cancellationToken) is not { } patientId)
        {
            return Unlinked<OpenReferral>("careloop_open_referrals");
        }

        var cases = await upstream.OpenCasesAsync(patientId, cancellationToken);
        return Answer("careloop_open_referrals", cases is null ? null : Referrals(cases));
    }

    [McpServerTool(Name = "careloop_between_visit_summary", Title = "CareLoop between-visit summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Counts and ranges from the last 30 days: home readings by kind, open alerts, open cases, overdue referrals, care gaps.")]
    public async Task<BetweenVisitAnswer> BetweenVisitSummaryAsync(CancellationToken cancellationToken)
    {
        if (await PatientAsync(cancellationToken) is not { } patientId)
        {
            logger.LogInformation("Connector tool {Tool}: no single Epic link", "careloop_between_visit_summary");
            return new BetweenVisitAnswer(false, true, null);
        }

        var readings = await upstream.ReadingsAsync(patientId, clock.GetUtcNow().AddDays(-Days), cancellationToken);
        var alerts = await upstream.AlertsAsync(patientId, cancellationToken);
        var cases = await upstream.OpenCasesAsync(patientId, cancellationToken);
        var gaps = await GapsAsync(patientId, cancellationToken);
        var complete = readings is not null && alerts is not null && cases is not null && gaps is not null;

        var trends = (readings ?? [])
            .GroupBy(r => r.Kind)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var values = g.OrderBy(r => r.RecordedAt).Select(r => r.Systolic ?? r.Value).OfType<decimal>().ToList();
                return new ReadingTrend(g.Key, g.Count(), values.Count == 0 ? null : values.Min(), values.Count == 0 ? null : values.Max(), values.LastOrDefault());
            })
            .ToList();
        var summary = new BetweenVisitSummary(
            Days, trends, alerts?.Count(a => a.Status != "Closed") ?? 0, cases?.Count ?? 0, cases is null ? 0 : Referrals(cases).Count, gaps?.Count ?? 0);
        logger.LogInformation("Connector tool {Tool} answered, complete {Complete}", "careloop_between_visit_summary", complete);
        return new BetweenVisitAnswer(true, complete, summary);
    }

    private static List<OpenReferral> Referrals(IReadOnlyList<CareLoopUpstream.CaseDto> cases) =>
        cases.SelectMany(c => c.Reasons.Where(r => r.Kind == "ReferralOverdue").Select(r => new OpenReferral(c.Id, r.Code, r.ObservedAt, c.Priority, r.Acknowledged)))
            .OrderBy(r => r.OverdueSince)
            .ToList();

    /// <summary>
    /// The CareLoop patient behind the Epic chart. Two CareLoop patients linked to one Epic record is ambiguous, so the
    /// answer is "not linked" rather than a guess (EC-CON-003).
    /// </summary>
    private async Task<Guid?> PatientAsync(CancellationToken cancellationToken)
    {
        var epicPatientId = CareLoopConnector.EpicPatientOf(http.HttpContext!);
        // shortcut: no index on epic_links.epic_patient_id; a scan is fine at sandbox scale, add one before real volumes.
        var matches = await db.EpicLinks.AsNoTracking().Where(l => l.EpicPatientId == epicPatientId).Select(l => l.PatientId).Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>A live Epic read, the same rules as the CDS Hooks cards. Null when Epic could not be read.</summary>
    private async Task<IReadOnlyList<CareGap>?> GapsAsync(Guid patientId, CancellationToken cancellationToken)
    {
        try
        {
            if (await sync.ReadCareGapInputsAsync(patientId, cancellationToken) is not var (patient, conditions, observations))
            {
                return null;
            }

            var result = await CareGaps.FindAsync(
                patient, FhirSummaryMapper.Resources<Condition>(conditions), FhirSummaryMapper.Resources<Observation>(observations),
                CareGaps.Rules, terminology, clock.GetUtcNow(), cancellationToken);
            return result.Gaps;
        }
        catch (Exception e) when (e is EpicUnavailableException or EpicUnauthorizedException or EpicReadException or SmartException)
        {
            logger.LogWarning("Connector care-gap read failed ({Reason})", e.GetType().Name);
            return null;
        }
    }

    private ConnectorAnswer<T> Answer<T>(string tool, IReadOnlyList<T>? items)
    {
        logger.LogInformation("Connector tool {Tool} returned {Count} items, complete {Complete}", tool, items?.Count ?? 0, items is not null);
        return new ConnectorAnswer<T>(true, items is not null, items ?? []);
    }

    private ConnectorAnswer<T> Unlinked<T>(string tool)
    {
        logger.LogInformation("Connector tool {Tool}: no single Epic link", tool);
        return new ConnectorAnswer<T>(false, true, []);
    }
}

/// <summary>
/// Reads CareLoop's own records through the gateway (5 s timeout). A source that fails answers null, so the tool says
/// "incomplete" instead of failing; only the route shape is logged, never the patient id.
/// </summary>
public sealed class CareLoopUpstream(HttpClient http, ILogger<CareLoopUpstream> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public Task<List<ReadingDto>?> ReadingsAsync(Guid patientId, DateTimeOffset from, CancellationToken cancellationToken) =>
        GetAsync<List<ReadingDto>>($"/readings/v1/patients/{patientId}/readings?from={Uri.EscapeDataString(from.ToString("O"))}", "readings", cancellationToken);

    public Task<List<AlertDto>?> AlertsAsync(Guid patientId, CancellationToken cancellationToken) =>
        GetAsync<List<AlertDto>>($"/readings/v1/patients/{patientId}/alerts", "alerts", cancellationToken);

    public Task<List<CaseDto>?> OpenCasesAsync(Guid patientId, CancellationToken cancellationToken) =>
        GetAsync<List<CaseDto>>($"/care-coordination/v1/worklist?patientId={patientId}", "worklist", cancellationToken);

    private async Task<T?> GetAsync<T>(string path, string source, CancellationToken cancellationToken)
        where T : class
    {
        if (http.BaseAddress is null)
        {
            return null;
        }

        try
        {
            using var response = await http.GetAsync(path, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            }

            logger.LogWarning("Connector source {Source} answered {Status}", source, (int)response.StatusCode);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Connector source {Source} unreachable ({Error})", source, e.GetType().Name);
        }

        return null;
    }

    public sealed record ReadingDto(string Kind, int? Systolic, int? Diastolic, decimal? Value, string Unit, DateTimeOffset RecordedAt);

    public sealed record AlertDto(string Kind, string Status);

    public sealed record ReasonDto(string Kind, string Code, DateTimeOffset ObservedAt, bool Acknowledged);

    public sealed record CaseDto(Guid Id, string Priority, IReadOnlyList<ReasonDto> Reasons);
}

public static class CareLoopConnector
{
    /// <summary>The Epic FHIR id of the chart the assistant has open. Placeholder until Epic documents how Agent Factory passes context (ADR 0016).</summary>
    public const string EpicPatientHeader = "X-Epic-Patient-Id";
    public const string Path = "/connector/mcp";
    public const string PatientClaim = "patient";
    public const string ToolPrefix = "careloop_";

    public static IServiceCollection AddCareLoopConnector(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ConnectorOptions>().BindConfiguration("Connector");
        var gateway = configuration["Connector:GatewayBaseUrl"];
        services.AddHttpClient<CareLoopUpstream>(h =>
        {
            h.Timeout = TimeSpan.FromSeconds(5);
            if (!string.IsNullOrEmpty(gateway))
            {
                h.BaseAddress = new Uri(gateway);
            }
        });
        return services;
    }

    /// <summary>A second MCP server on its own path, so Epic's assistants never see CareLoop's internal Epic FHIR tools.</summary>
    public static WebApplication MapCareLoopConnector(this WebApplication app)
    {
        app.MapMcp(Path).AddEndpointFilter(RequireEpicPatient);
        return app;
    }

    public static string EpicPatientOf(HttpContext context) => context.Request.Headers[EpicPatientHeader].ToString();

    private static ValueTask<object?> RequireEpicPatient(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var epicPatientId = EpicPatientOf(http);
        if (string.IsNullOrWhiteSpace(epicPatientId) || epicPatientId.Length > 64)
        {
            return ValueTask.FromResult<object?>(TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized, title: "No patient context", detail: $"The caller must send the open chart's Epic patient id in {EpicPatientHeader}."));
        }

        // The gateway validated the token; here only its patient claim is compared with the header, so a token for one
        // chart cannot read another.
        var claim = PatientClaimOf(http.Request.Headers.Authorization.ToString());
        var required = http.RequestServices.GetRequiredService<IOptions<ConnectorOptions>>().Value.RequirePatientClaim;
        if ((claim is null && required) || (claim is not null && claim != epicPatientId))
        {
            return ValueTask.FromResult<object?>(TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden, title: "Patient context mismatch", detail: "The token's patient does not match the requested chart."));
        }

        return next(context);
    }

    private static string? PatientClaimOf(string authorization)
    {
        const string bearer = "Bearer ";
        if (!authorization.StartsWith(bearer, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var handler = new JsonWebTokenHandler();
        var token = authorization[bearer.Length..].Trim();
        return handler.CanReadToken(token) && handler.ReadJsonWebToken(token).TryGetPayloadValue<string>(PatientClaim, out var patient) ? patient : null;
    }
}
