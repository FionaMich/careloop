namespace CareLoop.CareCoordination.Domain;

/// <summary>One case reduced to the four facts the journey chart shows. It carries no id, so nothing personal can reach the chart.</summary>
public sealed record JourneyCase(string? Programme, ReasonKind FirstReason, Priority Priority, CaseState State, string? OutcomeCode);

public sealed record JourneyNode(string Id, string Stage, string Label, int Value);

public sealed record JourneyLink(string Source, string Target, int Value);

/// <summary>Counts cases along programme, reason, priority and state. Counts only; the data is synthetic, so no small count is suppressed.</summary>
public static class JourneyFlows
{
    public const string NotEnrolled = "NotEnrolled";

    public static readonly string[] Stages = ["programme", "reason", "priority", "state"];

    public static (IReadOnlyList<JourneyNode> Nodes, IReadOnlyList<JourneyLink> Links) Build(IEnumerable<JourneyCase> cases)
    {
        var nodes = new Dictionary<string, (int Stage, string Label, int Rank, int Value)>();
        var links = new Dictionary<(string Source, string Target), int>();
        foreach (var @case in cases)
        {
            var path = Path(@case);
            for (var i = 0; i < path.Length; i++)
            {
                var id = $"{Stages[i]}:{path[i]}";
                var rank = i == 2 ? -(int)@case.Priority : 0;
                nodes[id] = (i, path[i], rank, nodes.GetValueOrDefault(id).Value + 1);
                if (i > 0)
                {
                    var key = ($"{Stages[i - 1]}:{path[i - 1]}", id);
                    links[key] = links.GetValueOrDefault(key) + 1;
                }
            }
        }

        // Priority keeps clinical order (Urgent first); every other stage lists the busiest node first.
        var orderedNodes = nodes
            .OrderBy(n => n.Value.Stage).ThenBy(n => n.Value.Rank).ThenByDescending(n => n.Value.Value).ThenBy(n => n.Value.Label, StringComparer.Ordinal)
            .Select(n => new JourneyNode(n.Key, Stages[n.Value.Stage], n.Value.Label, n.Value.Value))
            .ToList();
        var position = orderedNodes.Select((n, i) => (n.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var orderedLinks = links
            .OrderBy(l => position[l.Key.Source]).ThenBy(l => position[l.Key.Target])
            .Select(l => new JourneyLink(l.Key.Source, l.Key.Target, l.Value))
            .ToList();
        return (orderedNodes, orderedLinks);
    }

    private static string[] Path(JourneyCase c) =>
    [
        c.Programme ?? NotEnrolled,
        c.FirstReason.ToString(),
        c.Priority.ToString(),
        c.State == CaseState.Closed && c.OutcomeCode is not null ? $"Closed: {c.OutcomeCode}" : c.State.ToString(),
    ];
}
