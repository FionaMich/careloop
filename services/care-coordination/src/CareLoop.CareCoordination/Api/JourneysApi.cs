using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareCoordination.Api;

public sealed record SankeyWindow(DateTimeOffset From, DateTimeOffset To);

public sealed record SankeyView(
    DateTimeOffset GeneratedAt, SankeyWindow Window, int Patients, int Cases, double? MedianHoursToFirstContact, string[] Stages,
    IReadOnlyList<JourneyNode> Nodes, IReadOnlyList<JourneyLink> Links, IReadOnlyList<JourneyPath> Paths);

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
        var rows = await db.Cases.AsNoTracking()
            .Where(c => c.OpenedAt >= from && c.OpenedAt <= to)
            .Select(c => new
            {
                c.PatientId,
                Context = db.PatientContexts.Where(p => p.PatientId == c.PatientId).Select(p => new { p.Programme, Tier = (CareTier?)p.Tier }).FirstOrDefault(),
                First = c.Reasons.OrderBy(r => r.ObservedAt).Select(r => new { r.Kind, r.AlertKind }).First(),
                c.Priority,
                c.State,
                c.OutcomeCode,
                c.OpenedAt,
                FirstContact = c.Reasons.Min(r => r.AcknowledgedAt),
            })
            .ToListAsync(ct);
        var cases = rows.Select(r => new JourneyCase(
                r.Context?.Programme,
                r.Context?.Tier,
                r.First.AlertKind ?? r.First.Kind.ToString(),
                r.Priority,
                r.State,
                r.OutcomeCode,
                r.FirstContact is { } contact ? (contact - r.OpenedAt).TotalHours : null))
            .ToList();
        var (nodes, links, paths) = JourneyFlows.Build(cases);
        return Results.Ok(new SankeyView(to, new SankeyWindow(from, to), rows.Select(r => r.PatientId).Distinct().Count(), cases.Count, Median(cases), JourneyFlows.Stages, nodes, links, paths));
    }

    private static double? Median(IEnumerable<JourneyCase> cases)
    {
        var hours = cases.Where(c => c.HoursToFirstContact is not null).Select(c => c.HoursToFirstContact!.Value).Order().ToArray();
        return hours.Length == 0 ? null : Math.Round(hours.Length % 2 == 1 ? hours[hours.Length / 2] : (hours[(hours.Length / 2) - 1] + hours[hours.Length / 2]) / 2, 1);
    }
}
