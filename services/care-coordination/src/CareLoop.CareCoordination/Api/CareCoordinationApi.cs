using CareLoop.CareCoordination.Contracts;
using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace CareLoop.CareCoordination.Api;

public sealed record ReasonView(Guid Id, ReasonKind Kind, Guid SourceId, string Code, DateTimeOffset ObservedAt, bool AlertClosed, bool Acknowledged);

/// <summary>Ids and codes only. Names are joined from care-record by patient id in the staff app, never stored here.</summary>
public sealed record CaseView(
    Guid Id,
    Guid PatientId,
    string? Programme,
    CareTier? Tier,
    CaseState State,
    Priority Priority,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    string? AssignedTo,
    string? OutcomeCode,
    IReadOnlyList<ReasonView> Reasons);

public sealed record AssignRequest(string? StaffId);

public sealed record CloseRequest(string? OutcomeCode);

public static class CareCoordinationApi
{
    private const int WorklistLimit = 500;
    private const int MaxCodeLength = 100;

    public static RouteGroupBuilder MapCareCoordinationApi(this RouteGroupBuilder v1)
    {
        v1.MapGet("worklist", Worklist);
        v1.MapGet("journeys/sankey", JourneysApi.Sankey);
        v1.MapGet("cases/{id:guid}", async (Guid id, CareCoordinationDb db, CancellationToken ct) =>
            await Load(db, id, ct) is { } @case ? Results.Ok(await View(db, @case, ct)) : Results.NotFound());
        v1.MapPost("cases/{id:guid}/assign", Assign);
        v1.MapPost("cases/{id:guid}/close", Close);
        v1.MapPost("cases/{id:guid}/reasons/{reasonId:guid}/acknowledge", Acknowledge);
        return v1;
    }

    // With no state filter the worklist shows live cases only; ask for Closed explicitly to see history.
    private static async Task<List<CaseView>> Worklist(CareCoordinationDb db, CareTier? tier, string? programme, CaseState[]? state, Guid? patientId, CancellationToken ct)
    {
        CaseState[] states = state is { Length: > 0 } ? state : [CaseState.Open, CaseState.InProgress];
        var query = db.Cases.AsNoTracking().Where(c => states.Contains(c.State));
        if (patientId is { } id)
        {
            query = query.Where(c => c.PatientId == id);
        }
        if (tier is { } t)
        {
            query = query.Where(c => db.PatientContexts.Any(p => p.PatientId == c.PatientId && p.Tier == t));
        }

        if (programme is not null)
        {
            query = query.Where(c => db.PatientContexts.Any(p => p.PatientId == c.PatientId && p.Programme == programme));
        }

        var cases = await query.OrderByDescending(c => c.Priority).ThenBy(c => c.OpenedAt).Take(WorklistLimit).Include(c => c.Reasons).ToListAsync(ct);
        var patientIds = cases.Select(c => c.PatientId).Distinct().ToList();
        var contexts = await db.PatientContexts.AsNoTracking().Where(p => patientIds.Contains(p.PatientId)).ToDictionaryAsync(p => p.PatientId, ct);
        return cases.Select(c => ToView(c, contexts.GetValueOrDefault(c.PatientId))).ToList();
    }

    private static async Task<IResult> Assign(Guid id, AssignRequest request, IDbContextOutbox<CareCoordinationDb> outbox, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.StaffId) || request.StaffId.Length > MaxCodeLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["staffId"] = ["A staff id of up to 100 characters is required."] });
        }

        if (await Load(outbox.DbContext, id, ct) is not { } @case)
        {
            return Results.NotFound();
        }

        @case.Assign(request.StaffId);
        await outbox.SaveChangesAndFlushMessagesAsync(ct);
        return Results.Ok(await View(outbox.DbContext, @case, ct));
    }

    private static async Task<IResult> Close(Guid id, CloseRequest request, IDbContextOutbox<CareCoordinationDb> outbox, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.OutcomeCode) || request.OutcomeCode.Length > MaxCodeLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["outcomeCode"] = ["An outcome code of up to 100 characters is required."] });
        }

        if (await Load(outbox.DbContext, id, ct) is not { } @case)
        {
            return Results.NotFound();
        }

        @case.Close(request.OutcomeCode, DateTimeOffset.UtcNow);
        await outbox.PublishAsync(new CaseClosed(@case.Id, @case.PatientId, request.OutcomeCode));
        await outbox.SaveChangesAndFlushMessagesAsync(ct);
        return Results.Ok(await View(outbox.DbContext, @case, ct));
    }

    private static async Task<IResult> Acknowledge(Guid id, Guid reasonId, CareCoordinationDb db, CancellationToken ct)
    {
        if (await Load(db, id, ct) is not { } @case || @case.Reasons.All(r => r.Id != reasonId))
        {
            return Results.NotFound();
        }

        @case.Acknowledge(reasonId, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await View(db, @case, ct));
    }

    private static Task<Case?> Load(CareCoordinationDb db, Guid id, CancellationToken ct) =>
        db.Cases.Include(c => c.Reasons).SingleOrDefaultAsync(c => c.Id == id, ct);

    private static async Task<CaseView> View(CareCoordinationDb db, Case @case, CancellationToken ct) =>
        ToView(@case, await db.PatientContexts.AsNoTracking().SingleOrDefaultAsync(p => p.PatientId == @case.PatientId, ct));

    private static CaseView ToView(Case c, PatientContext? context) => new(
        c.Id, c.PatientId, context?.Programme, context?.Tier, c.State, c.Priority, c.OpenedAt, c.ClosedAt, c.AssignedTo, c.OutcomeCode,
        c.Reasons.OrderBy(r => r.ObservedAt).Select(r => new ReasonView(r.Id, r.Kind, r.SourceId, r.Code, r.ObservedAt, r.AlertClosedAt is not null, r.AcknowledgedAt is not null)).ToList());
}
