using CareLoop.Readings.Domain;
using CareLoop.Readings.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Readings.Api;

/// <summary>Request fields are nullable so a missing one is a 400 naming it, never a silent default.</summary>
public sealed record RecordReadingRequest(Guid? Id, Guid? PatientId, ReadingKind? Kind, int? Systolic, int? Diastolic, decimal? Value, string? Unit, DateTimeOffset? RecordedAt, ReadingSource? Source);

public sealed record ReadingView(Guid Id, Guid PatientId, ReadingKind Kind, int? Systolic, int? Diastolic, decimal? Value, string Unit, DateTimeOffset RecordedAt, ReadingSource Source, DateTimeOffset ReceivedAt)
{
    public static ReadingView From(Reading r) => new(r.Id, r.PatientId, r.Kind, r.Systolic, r.Diastolic, r.Value, r.Unit, r.LocalRecordedAt, r.Source, r.ReceivedAt);
}

public sealed record RecordReadingResponse(ReadingView Reading, Guid? AlertId);

public sealed record AlertView(
    Guid Id, Guid PatientId, ReadingKind Kind, AlertStatus Status, Guid ThresholdId, Guid ReadingId, decimal ObservedValue, Tier? Tier,
    DateTimeOffset RaisedAt, DateTimeOffset? AcknowledgedAt, DateTimeOffset? ClosedAt, IReadOnlyList<Guid> ReadingIds)
{
    public static AlertView From(Alert a) => new(
        a.Id, a.PatientId, a.Kind, a.Status, a.ThresholdId, a.ReadingId, a.ObservedValue, a.Tier, a.RaisedAt, a.AcknowledgedAt, a.ClosedAt,
        a.Readings.Select(r => r.ReadingId).ToList());
}

public sealed record ThresholdView(Guid Id, Programme Programme, Metric Metric, ReadingKind Kind, ThresholdRule Rule, decimal? Lower, decimal? Upper, int? WindowDays, int ConsecutiveRequired, DateTimeOffset UpdatedAt)
{
    public static ThresholdView From(Threshold t) => new(t.Id, t.Programme, t.Metric, t.Kind, t.Rule, t.Lower, t.Upper, t.WindowDays, t.ConsecutiveRequired, t.UpdatedAt);
}

public sealed record SetThresholdRequest(ThresholdRule? Rule, decimal? Lower, decimal? Upper, int? WindowDays, int? ConsecutiveRequired);

public static class ReadingsApi
{
    private static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);
    private const int MaxReadingsPerQuery = 1000;

    public static RouteGroupBuilder MapReadingsApi(this RouteGroupBuilder v1)
    {
        v1.MapPost("/readings", RecordAsync);
        v1.MapGet("/patients/{patientId:guid}/readings", ListReadingsAsync);
        v1.MapGet("/patients/{patientId:guid}/alerts", ListAlertsAsync);
        v1.MapPost("/alerts/{alertId:guid}/acknowledge", (Guid alertId, ReadingCommands commands, CancellationToken ct) => ApplyAsync(alertId, AlertAction.Acknowledge, commands, ct));
        v1.MapPost("/alerts/{alertId:guid}/close", (Guid alertId, ReadingCommands commands, CancellationToken ct) => ApplyAsync(alertId, AlertAction.Close, commands, ct));
        v1.MapGet("/thresholds", ListThresholdsAsync);
        v1.MapPut("/thresholds/{programme}/{metric}", SetThresholdAsync);
        return v1;
    }

    private static async Task<Results<Created<RecordReadingResponse>, Ok<RecordReadingResponse>, ValidationProblem, ProblemHttpResult>> RecordAsync(
        RecordReadingRequest request, ReadingCommands commands, TimeProvider clock, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Id == Guid.Empty)
        {
            errors["id"] = ["Omit the id or send a non-empty one."];
        }

        if (request.PatientId is null || request.PatientId == Guid.Empty)
        {
            errors["patientId"] = ["Required."];
        }

        if (request.Kind is null)
        {
            errors["kind"] = ["Required."];
        }

        if (request.RecordedAt is null)
        {
            errors["recordedAt"] = ["Required."];
        }

        if (request.Source is null)
        {
            errors["source"] = ["Required."];
        }

        Measurement? measurement = null;
        if (request.Kind is { } kind && !Measurement.TryCreate(kind, request.Systolic, request.Diastolic, request.Value, out measurement, out var shapeError))
        {
            errors["value"] = [shapeError!];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (request.Unit is { } unit && !string.Equals(unit, PlausibilityRules.UnitOf(request.Kind!.Value), StringComparison.OrdinalIgnoreCase))
        {
            return Unprocessable("unit", $"{request.Kind} is recorded in {PlausibilityRules.UnitOf(request.Kind!.Value)}.");
        }

        if (PlausibilityRules.FirstViolation(measurement!.Observations) is { } violated)
        {
            return Unprocessable(violated.Rule, $"{violated.Metric} must be between {violated.Min} and {violated.Max} {violated.Unit}.");
        }

        if (request.RecordedAt!.Value > clock.GetUtcNow() + FutureTolerance)
        {
            return Unprocessable("recorded-at-in-future", "A reading cannot be recorded more than 5 minutes in the future.");
        }

        var recorded = await commands.RecordAsync(
            new NewReading(request.Id ?? Guid.CreateVersion7(), request.PatientId!.Value, measurement, request.RecordedAt.Value, request.Source!.Value), cancellationToken);
        var response = new RecordReadingResponse(ReadingView.From(recorded.Reading), recorded.AlertId);
        return recorded.IsNew
            ? TypedResults.Created($"/v1/patients/{recorded.Reading.PatientId}/readings", response)
            : TypedResults.Ok(response);
    }

    private static async Task<Ok<List<ReadingView>>> ListReadingsAsync(
        Guid patientId, ReadingKind? kind, DateTimeOffset? from, DateTimeOffset? to, ReadingsDb db, CancellationToken cancellationToken)
    {
        var query = db.Readings.AsNoTracking().Where(r => r.PatientId == patientId);
        if (kind is { } k)
        {
            query = query.Where(r => r.Kind == k);
        }

        if (from?.ToUniversalTime() is { } fromUtc)
        {
            query = query.Where(r => r.RecordedAt >= fromUtc);
        }

        if (to?.ToUniversalTime() is { } toUtc)
        {
            query = query.Where(r => r.RecordedAt <= toUtc);
        }

        var readings = await query.OrderBy(r => r.RecordedAt).Take(MaxReadingsPerQuery).ToListAsync(cancellationToken);
        return TypedResults.Ok(readings.Select(ReadingView.From).ToList());
    }

    private static async Task<Ok<List<AlertView>>> ListAlertsAsync(Guid patientId, ReadingsDb db, CancellationToken cancellationToken)
    {
        var alerts = await db.Alerts.AsNoTracking().Include(a => a.Readings)
            .Where(a => a.PatientId == patientId).OrderByDescending(a => a.RaisedAt).ToListAsync(cancellationToken);
        return TypedResults.Ok(alerts.Select(AlertView.From).ToList());
    }

    private static async Task<Results<Ok<AlertView>, NotFound>> ApplyAsync(Guid alertId, AlertAction action, ReadingCommands commands, CancellationToken cancellationToken) =>
        await commands.ApplyAsync(alertId, action, cancellationToken) is { } alert ? TypedResults.Ok(AlertView.From(alert)) : TypedResults.NotFound();

    private static async Task<Ok<List<ThresholdView>>> ListThresholdsAsync(ReadingsDb db, CancellationToken cancellationToken)
    {
        var thresholds = await db.Thresholds.AsNoTracking().OrderBy(t => t.Programme).ThenBy(t => t.Metric).ToListAsync(cancellationToken);
        return TypedResults.Ok(thresholds.Select(ThresholdView.From).ToList());
    }

    private static async Task<Results<Ok<ThresholdView>, ValidationProblem>> SetThresholdAsync(
        Programme programme, Metric metric, SetThresholdRequest request, ReadingCommands commands, CancellationToken cancellationToken)
    {
        if (request.Rule is not { } rule)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["rule"] = ["Required."] });
        }

        var consecutive = request.ConsecutiveRequired ?? 1;
        if (Threshold.Validate(rule, request.Lower, request.Upper, request.WindowDays, consecutive) is { } error)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["threshold"] = [error] });
        }

        var threshold = await commands.SetThresholdAsync(programme, metric, rule, request.Lower, request.Upper, request.WindowDays, consecutive, cancellationToken);
        return TypedResults.Ok(ThresholdView.From(threshold));
    }

    private static ProblemHttpResult Unprocessable(string rule, string detail) => TypedResults.Problem(
        statusCode: StatusCodes.Status422UnprocessableEntity, title: "Implausible reading", detail: detail,
        extensions: new Dictionary<string, object?> { ["rule"] = rule });
}
