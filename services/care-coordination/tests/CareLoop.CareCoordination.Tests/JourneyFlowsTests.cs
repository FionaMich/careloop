using System.Text.Json;
using CareLoop.CareCoordination.Domain;
using FsCheck.Xunit;

namespace CareLoop.CareCoordination.Tests;

public sealed class JourneyFlowsTests
{
    private static JourneyCase ToCase((byte Programme, ReasonKind Reason, Priority Priority, CaseState State, bool Outcome, byte Hours) c) =>
        new(c.Programme % 4 == 0 ? null : $"P{c.Programme % 4}", c.Programme % 5 == 0 ? null : (CareTier)(c.Programme % 3), c.Reason.ToString(),
            c.Priority, c.State, c.Outcome ? "alerts_resolved" : null, c.Hours % 7 == 0 ? null : c.Hours);

    private static JourneyCase Case(string? programme, string reason, Priority priority, CaseState state, string? outcome, double? hours = 2) =>
        new(programme, CareTier.Medium, reason, priority, state, outcome, hours);

    [Property(MaxTest = 200)]
    public bool Every_node_is_the_sum_of_its_links_every_stage_counts_every_case_and_paths_add_up((byte, ReasonKind, Priority, CaseState, bool, byte)[] input)
    {
        var cases = input.Select(ToCase).ToList();
        var (nodes, links, paths) = JourneyFlows.Build(cases);
        var inbound = links.GroupBy(l => l.Target).ToDictionary(g => g.Key, g => g.Sum(l => l.Value));
        var outbound = links.GroupBy(l => l.Source).ToDictionary(g => g.Key, g => g.Sum(l => l.Value));
        var first = JourneyFlows.Stages[0];
        var last = JourneyFlows.Stages[^1];
        return nodes.All(n => (n.Stage == first || inbound.GetValueOrDefault(n.Id) == n.Value) && (n.Stage == last || outbound.GetValueOrDefault(n.Id) == n.Value))
               && nodes.All(n => inbound.ContainsKey(n.Id) || outbound.ContainsKey(n.Id))
               && JourneyFlows.Stages.All(stage => nodes.Where(n => n.Stage == stage).Sum(n => n.Value) == cases.Count)
               && links.All(l => l.Value > 0) && nodes.All(n => n.Value > 0)
               && paths.Sum(p => p.Count) == cases.Count
               && paths.All(p => p.Nodes.Count == JourneyFlows.Stages.Length)
               && nodes.All(n => paths.Where(p => p.Nodes.Contains(n.Id)).Sum(p => p.Count) == n.Value);
    }

    [Theory]
    [InlineData(1.5, CaseState.InProgress, ContactBand.Within4Hours)]
    [InlineData(4.0, CaseState.Closed, ContactBand.Within4Hours)]
    [InlineData(4.1, CaseState.Closed, ContactBand.SameDay)]
    [InlineData(30.0, CaseState.Closed, ContactBand.Within3Days)]
    [InlineData(96.0, CaseState.Closed, ContactBand.Over3Days)]
    [InlineData(null, CaseState.Closed, ContactBand.ClosedBeforeContact)]
    [InlineData(null, CaseState.Open, ContactBand.AwaitingContact)]
    public void First_contact_falls_in_the_band_its_hours_name(double? hours, CaseState state, ContactBand band) =>
        Assert.Equal(band, JourneyFlows.Band(Case("Hypertension", "BloodPressure", Priority.High, state, null, hours)));

    [Fact]
    public void A_closed_case_with_an_outcome_ends_at_its_own_outcome_node_and_one_without_ends_at_closed()
    {
        var (nodes, _, _) = JourneyFlows.Build(
        [
            Case("Hypertension", "BloodPressure", Priority.Urgent, CaseState.Closed, "alerts_resolved"),
            Case("Hypertension", "BloodPressure", Priority.Urgent, CaseState.Closed, null),
            Case(null, "MissedCheckIn", Priority.Low, CaseState.Open, null),
        ]);
        var states = nodes.Where(n => n.Stage == "state").Select(n => n.Label).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Closed", "Closed: alerts_resolved", "Open"], states);
        Assert.Contains(nodes, n => n.Id == "programme:NotEnrolled" && n.Value == 1);
    }

    [Fact]
    public void Priority_and_contact_nodes_keep_clinical_order_and_the_output_has_no_identifier()
    {
        var (nodes, links, paths) = JourneyFlows.Build(
        [
            Case("Diabetes", "ReferralOverdue", Priority.Low, CaseState.Open, null, null),
            Case("Diabetes", "ReferralOverdue", Priority.Low, CaseState.Open, null, null),
            Case("Diabetes", "Glucose", Priority.Urgent, CaseState.InProgress, null, 50),
        ]);
        Assert.Equal(["Urgent", "Low"], nodes.Where(n => n.Stage == "priority").Select(n => n.Label));
        Assert.Equal(["Within3Days", "AwaitingContact"], nodes.Where(n => n.Stage == "contact").Select(n => n.Label));
        var json = JsonSerializer.Serialize(new { nodes, links, paths });
        Assert.DoesNotMatch("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", json);
        Assert.DoesNotContain("patient", json, StringComparison.OrdinalIgnoreCase);
    }
}
