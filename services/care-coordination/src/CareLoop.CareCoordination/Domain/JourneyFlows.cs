namespace CareLoop.CareCoordination.Domain;

/// <summary>
/// One case reduced to the facts the journey chart shows. It carries no id, so nothing personal can reach the chart.
/// <paramref name="Reason"/> is the alert kind (BloodPressure, Weight, ...) for an alert, otherwise the reason kind.
/// </summary>
public sealed record JourneyCase(
    string? Programme, CareTier? Tier, string Reason, Priority Priority, CaseState State, string? OutcomeCode, double? HoursToFirstContact);

public sealed record JourneyNode(string Id, string Stage, string Label, int Value);

public sealed record JourneyLink(string Source, string Target, int Value);

/// <summary>One complete route through every stage and how many cases took it, so the chart can follow exact paths.</summary>
public sealed record JourneyPath(IReadOnlyList<string> Nodes, int Count);

/// <summary>How long after a case opened someone on the care team first acknowledged it. Declared in clinical order.</summary>
public enum ContactBand { Within4Hours, SameDay, Within3Days, Over3Days, ClosedBeforeContact, AwaitingContact }

/// <summary>Counts cases along six stages. Counts only; the data is synthetic, so no small count is suppressed.</summary>
public static class JourneyFlows
{
    public const string NotEnrolled = "NotEnrolled";
    public const string NoTier = "Unknown";

    public static readonly string[] Stages = ["programme", "tier", "reason", "priority", "contact", "state"];

    public static ContactBand Band(JourneyCase c) => c.HoursToFirstContact switch
    {
        null => c.State == CaseState.Closed ? ContactBand.ClosedBeforeContact : ContactBand.AwaitingContact,
        <= 4 => ContactBand.Within4Hours,
        <= 24 => ContactBand.SameDay,
        <= 72 => ContactBand.Within3Days,
        _ => ContactBand.Over3Days,
    };

    public static (IReadOnlyList<JourneyNode> Nodes, IReadOnlyList<JourneyLink> Links, IReadOnlyList<JourneyPath> Paths) Build(IEnumerable<JourneyCase> cases)
    {
        var nodes = new Dictionary<string, (int Stage, string Label, int Rank, int Value)>();
        var links = new Dictionary<(string Source, string Target), int>();
        var paths = new Dictionary<string, (string[] Nodes, int Count)>();
        foreach (var @case in cases)
        {
            var steps = Path(@case);
            var ids = new string[steps.Length];
            for (var i = 0; i < steps.Length; i++)
            {
                ids[i] = $"{Stages[i]}:{steps[i].Label}";
                nodes[ids[i]] = (i, steps[i].Label, steps[i].Rank, nodes.GetValueOrDefault(ids[i]).Value + 1);
                if (i > 0)
                {
                    links[(ids[i - 1], ids[i])] = links.GetValueOrDefault((ids[i - 1], ids[i])) + 1;
                }
            }

            var key = string.Join('|', ids);
            paths[key] = (ids, paths.GetValueOrDefault(key).Count + 1);
        }

        // Tier, priority and contact keep clinical order; programme, reason and state list the busiest node first.
        var orderedNodes = nodes
            .OrderBy(n => n.Value.Stage).ThenBy(n => n.Value.Rank).ThenByDescending(n => n.Value.Value).ThenBy(n => n.Value.Label, StringComparer.Ordinal)
            .Select(n => new JourneyNode(n.Key, Stages[n.Value.Stage], n.Value.Label, n.Value.Value))
            .ToList();
        var position = orderedNodes.Select((n, i) => (n.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var orderedLinks = links
            .OrderBy(l => position[l.Key.Source]).ThenBy(l => position[l.Key.Target])
            .Select(l => new JourneyLink(l.Key.Source, l.Key.Target, l.Value))
            .ToList();
        var orderedPaths = paths.Values
            .OrderByDescending(p => p.Count).ThenBy(p => string.Join('|', p.Nodes), StringComparer.Ordinal)
            .Select(p => new JourneyPath(p.Nodes, p.Count))
            .ToList();
        return (orderedNodes, orderedLinks, orderedPaths);
    }

    private static (string Label, int Rank)[] Path(JourneyCase c) =>
    [
        (c.Programme ?? NotEnrolled, 0),
        c.Tier is { } tier ? (tier.ToString(), -(int)tier) : (NoTier, 1),
        (c.Reason, 0),
        (c.Priority.ToString(), -(int)c.Priority),
        (Band(c).ToString(), (int)Band(c)),
        (c.State == CaseState.Closed && c.OutcomeCode is not null ? $"Closed: {c.OutcomeCode}" : c.State.ToString(), 0),
    ];
}
