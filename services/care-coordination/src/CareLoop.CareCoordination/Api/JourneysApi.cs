using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareCoordination.Api;

public sealed record SankeyWindow(DateTimeOffset From, DateTimeOffset To);

public sealed record SankeyView(DateTimeOffset GeneratedAt, SankeyWindow Window, int Cases, string[] Stages, IReadOnlyList<JourneyNode> Nodes, IReadOnlyList<JourneyLink> Links);

public static class JourneysApi
{
    public const int DefaultDays = 90;
    public const int MaxDays = 365;

    public static async Task<IResult> Sankey(CareCoordinationDb db, int? days, CancellationToken ct)
    {
        var window = days ?? DefaultDays;
        if (window is < 1 or > MaxDays)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["days"] = [$"days must be between 1 and {MaxDays}."] });
        }

        var to = DateTimeOffset.UtcNow;
        var from = to.AddDays(-window);
        var cases = await db.Cases.AsNoTracking()
            .Where(c => c.OpenedAt >= from && c.OpenedAt <= to)
            .Select(c => new JourneyCase(
                db.PatientContexts.Where(p => p.PatientId == c.PatientId).Select(p => p.Programme).FirstOrDefault(),
                c.Reasons.OrderBy(r => r.ObservedAt).Select(r => r.Kind).First(),
                c.Priority,
                c.State,
                c.OutcomeCode))
            .ToListAsync(ct);
        var (nodes, links) = JourneyFlows.Build(cases);
        return Results.Ok(new SankeyView(to, new SankeyWindow(from, to), cases.Count, JourneyFlows.Stages, nodes, links));
    }
}
