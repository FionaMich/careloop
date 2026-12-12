using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CareLoop.EpicIntegration.Domain;
using CareLoop.EpicIntegration.Infrastructure;
using Hl7.Fhir.Model;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace CareLoop.EpicIntegration.Api;

public sealed record CdsFhirAuthorization(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("token_type")] string? TokenType,
    [property: JsonPropertyName("scope")] string? Scope);

public sealed record CdsContext(string? UserId, string? PatientId);

public sealed record CdsHookRequest(
    string? Hook, string? HookInstance, string? FhirServer, CdsFhirAuthorization? FhirAuthorization, CdsContext? Context,
    Dictionary<string, JsonElement>? Prefetch);

public sealed record CdsService(string Hook, string Id, string Title, string Description, IReadOnlyDictionary<string, string> Prefetch);

public sealed record CdsDiscovery(IReadOnlyList<CdsService> Services);

public sealed record CardSource(string Label, string? Topic = null);

public sealed record CardLink(string Label, string Url, string Type);

public sealed record Card(
    string Uuid, string Summary, string Indicator, string Detail, CardSource Source,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CardLink>? Links);

public sealed record CdsResponse(IReadOnlyList<Card> Cards);

/// <summary>
/// CDS Hooks 2.0 for Epic: discovery at <c>/cds-services</c> and one <c>patient-view</c> service that turns the
/// care-gap rules into cards. Every call must carry the EHR's signed JWT (<see cref="CdsJwtValidator"/>).
/// </summary>
public static partial class CdsHooksApi
{
    public const string ServiceId = "careloop-care-gaps";
    public const string HookName = "patient-view";

    public static readonly IReadOnlyDictionary<string, string> PrefetchTemplates = new Dictionary<string, string>
    {
        ["patient"] = "Patient/{{context.patientId}}",
        ["conditions"] = "Condition?patient={{context.patientId}}&category=problem-list-item",
        ["observations"] = "Observation?patient={{context.patientId}}&code=" + string.Join(",", CareGaps.AllLoinc.Select(c => $"{CareGaps.Loinc}|{c}")),
    };

    public static WebApplication MapCdsHooks(this WebApplication app)
    {
        var group = app.MapGroup("/cds-services").WithTags("CDS Hooks");
        group.MapGet("", DiscoverAsync);
        group.MapPost($"/{ServiceId}", EvaluateAsync);
        return app;
    }

    private static async Task<Results<Ok<CdsDiscovery>, UnauthorizedHttpResult>> DiscoverAsync(
        HttpRequest http, CdsJwtValidator jwt, IOptions<CdsHooksOptions> options, CancellationToken cancellationToken)
    {
        if (await jwt.ValidateAsync(http.Headers.Authorization, Endpoint(options.Value, null), cancellationToken) is null)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(new CdsDiscovery(
        [
            new CdsService(HookName, ServiceId, "CareLoop care gaps",
                "Chronic-care measurements that are overdue for hypertension, diabetes and heart failure, from clinician-set rules.", PrefetchTemplates),
        ]));
    }

    private static async Task<Results<Ok<CdsResponse>, UnauthorizedHttpResult, ValidationProblem, ProblemHttpResult>> EvaluateAsync(
        CdsHookRequest request, HttpRequest http, CdsJwtValidator jwt, EpicFhirClient epic, ITerminology terminology,
        IOptions<CdsHooksOptions> options, TimeProvider clock, ILogger<CdsHookRequest> logger, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (await jwt.ValidateAsync(http.Headers.Authorization, Endpoint(settings, ServiceId), cancellationToken) is null)
        {
            return TypedResults.Unauthorized();
        }

        var errors = new Dictionary<string, string[]>();
        if (request.Hook != HookName)
        {
            errors["hook"] = [$"Only {HookName} is supported."];
        }

        if (!Guid.TryParse(request.HookInstance, out _))
        {
            errors["hookInstance"] = ["Required: a UUID."];
        }

        var patientId = request.Context?.PatientId;
        if (patientId is null || !FhirId().IsMatch(patientId))
        {
            errors["context.patientId"] = ["Required: a FHIR resource id."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var prefetch = request.Prefetch ?? [];
        var patient = Prefetched<Patient>(prefetch, "patient");
        var conditions = Prefetched<Bundle>(prefetch, "conditions");
        var observations = Prefetched<Bundle>(prefetch, "observations");

        // A prefetched Patient for anyone else is a client error: never show one patient's gaps on another's chart.
        if (patient is not null && patient.Id != patientId)
        {
            return Precondition("The prefetched Patient is not the patient in context.");
        }

        if (patient is null || conditions is null || observations is null)
        {
            if (Allowed(settings, request.FhirServer) is not { } server || string.IsNullOrEmpty(request.FhirAuthorization?.AccessToken))
            {
                return Precondition("Prefetch is incomplete and no usable fhirServer and fhirAuthorization were sent.");
            }

            var token = request.FhirAuthorization.AccessToken;
            patient ??= await epic.ReadAsync<Patient>(server, token, $"Patient/{patientId}", cancellationToken);
            conditions ??= await epic.ReadAsync<Bundle>(server, token, Query(PrefetchTemplates["conditions"], patientId!), cancellationToken);
            observations ??= await epic.ReadAsync<Bundle>(server, token, Query(PrefetchTemplates["observations"], patientId!), cancellationToken);
            if (patient.Id != patientId)
            {
                return Precondition("The FHIR server returned a different Patient.");
            }
        }

        // shortcut: only the first page of each bundle is read; enough while Epic returns one page for these searches, follow `next` links if that changes.
        var result = await CareGaps.FindAsync(
            patient, FhirSummaryMapper.Resources<Condition>(conditions), FhirSummaryMapper.Resources<Observation>(observations),
            CareGaps.Rules, terminology, clock.GetUtcNow(), cancellationToken);

        // Identifiers only: the hook instance is a random UUID chosen by the EHR, nothing here names the patient.
        logger.LogInformation("CDS hook {HookInstance} answered {CardCount} care-gap cards, terminology fallback {TerminologyFallback}",
            request.HookInstance, result.Gaps.Count, result.TerminologyFellBack);

        return TypedResults.Ok(new CdsResponse(result.Gaps.Select(g => ToCard(g, settings)).ToList()));
    }

    private static Card ToCard(CareGap gap, CdsHooksOptions settings)
    {
        var last = gap.LastMeasuredAt is { } at ? $"last recorded {at:yyyy-MM-dd}" : "none on record";
        var detail = $"Epic chart: {gap.Rule.Measure} {last}. CareLoop rule `{gap.Rule.Id}`: {gap.Rule.Measure} at least every " +
                     $"{gap.Rule.MaxAgeDays} days on the {gap.Rule.Programme} programme. Synthetic data, CareLoop demonstration.";
        IReadOnlyList<CardLink>? links = string.IsNullOrEmpty(settings.SmartLaunchUrl) ? null : [new CardLink("Open CareLoop", settings.SmartLaunchUrl, "smart")];
        return new Card(Guid.NewGuid().ToString(), gap.Rule.Summary, "warning", detail, new CardSource("CareLoop care-gap rules", null), links);
    }

    private static string Endpoint(CdsHooksOptions settings, string? serviceId) =>
        settings.PublicBaseUrl.TrimEnd('/') + "/cds-services" + (serviceId is null ? "" : $"/{serviceId}");

    /// <summary>The fhirServer as a base URI ending in '/', only when it is on the allow-list.</summary>
    private static Uri? Allowed(CdsHooksOptions settings, string? fhirServer)
    {
        var wanted = fhirServer?.TrimEnd('/');
        return wanted is not null && settings.AllowedFhirServers.Any(s => string.Equals(s.TrimEnd('/'), wanted, StringComparison.OrdinalIgnoreCase))
            ? new Uri(wanted + "/")
            : null;
    }

    internal static string Query(string template, string patientId) => template.Replace("{{context.patientId}}", patientId, StringComparison.Ordinal);

    /// <summary>A prefetch entry, or null when it is absent, null, an OperationOutcome or not the expected resource.</summary>
    private static T? Prefetched<T>(Dictionary<string, JsonElement> prefetch, string key)
        where T : Resource
    {
        if (!prefetch.TryGetValue(key, out var element) || element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            return element.Deserialize<Resource>(EpicFhirClient.FhirJson) as T;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ProblemHttpResult Precondition(string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Prefetch required", detail: detail);

    [GeneratedRegex("^[A-Za-z0-9\\-\\.]{1,64}$")]
    private static partial Regex FhirId();
}
