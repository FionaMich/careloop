using System.Text.Json;
using CareLoop.CareCoordination.Domain;
using FsCheck.Xunit;

namespace CareLoop.CareCoordination.Tests;

public sealed class JourneyFlowsTests
{
    private static JourneyCase ToCase((byte Programme, ReasonKind Reason, Priority Priority, CaseState State, bool Outcome) c) =>
        new(c.Programme % 4 == 0 ? null : $"P{c.Programme % 4}", c.Reason, c.Priority, c.State, c.Outcome ? "alerts_resolved" : null);

    [Property(MaxTest = 200)]
    public bool Every_node_is_the_sum_of_its_links_and_every_stage_counts_every_case((byte, ReasonKind, Priority, CaseState, bool)[] input)
    {
        var cases = input.Select(ToCase).ToList();
        var (nodes, links) = JourneyFlows.Build(cases);
        var inbound = links.GroupBy(l => l.Target).ToDictionary(g => g.Key, g => g.Sum(l => l.Value));
        var outbound = links.GroupBy(l => l.Source).ToDictionary(g => g.Key, g => g.Sum(l => l.Value));
        var first = JourneyFlows.Stages[0];
        var last = JourneyFlows.Stages[^1];
        return nodes.All(n => (n.Stage == first || inbound.GetValueOrDefault(n.Id) == n.Value) && (n.Stage == last || outbound.GetValueOrDefault(n.Id) == n.Value))
               && nodes.All(n => inbound.ContainsKey(n.Id) || outbound.ContainsKey(n.Id))
               && JourneyFlows.Stages.All(stage => nodes.Where(n => n.Stage == stage).Sum(n => n.Value) == cases.Count)
               && links.All(l => l.Value > 0) && nodes.All(n => n.Value > 0);
    }

    [Fact]
    public void A_closed_case_with_an_outcome_ends_at_its_own_outcome_node_and_one_without_ends_at_closed()
    {
        var (nodes, _) = JourneyFlows.Build(
        [
            new JourneyCase("Hypertension", ReasonKind.AlertRaised, Priority.Urgent, CaseState.Closed, "alerts_resolved"),
            new JourneyCase("Hypertension", ReasonKind.AlertRaised, Priority.Urgent, CaseState.Closed, null),
            new JourneyCase(null, ReasonKind.MissedCheckIn, Priority.Low, CaseState.Open, null),
        ]);
        var states = nodes.Where(n => n.Stage == "state").Select(n => n.Label).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Closed", "Closed: alerts_resolved", "Open"], states);
        Assert.Contains(nodes, n => n.Id == "programme:NotEnrolled" && n.Value == 1);
    }

    [Fact]
    public void Priority_nodes_keep_clinical_order_and_the_output_has_no_identifier()
    {
        var (nodes, links) = JourneyFlows.Build(
        [
            new JourneyCase("Diabetes", ReasonKind.ReferralOverdue, Priority.Low, CaseState.Open, null),
            new JourneyCase("Diabetes", ReasonKind.ReferralOverdue, Priority.Low, CaseState.Open, null),
            new JourneyCase("Diabetes", ReasonKind.AlertRaised, Priority.Urgent, CaseState.InProgress, null),
        ]);
        Assert.Equal(["Urgent", "Low"], nodes.Where(n => n.Stage == "priority").Select(n => n.Label));
        var json = JsonSerializer.Serialize(new { nodes, links });
        Assert.DoesNotMatch("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", json);
        Assert.DoesNotContain("patient", json, StringComparison.OrdinalIgnoreCase);
    }
}
