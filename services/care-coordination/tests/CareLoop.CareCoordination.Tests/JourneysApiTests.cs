using System.Net;
using System.Net.Http.Json;
using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CareLoop.CareCoordination.Tests;

public sealed class JourneysApiTests(IntegrationFixture fixture)
{
    [Fact]
    public async Task The_sankey_counts_cases_opened_inside_the_window_only_and_carries_no_patient_id()
    {
        var ct = TestContext.Current.CancellationToken;
        var recent = Harness.NewProgramme();
        var old = Harness.NewProgramme();
        var now = DateTimeOffset.UtcNow;
        var patient = Guid.NewGuid();
        using (var scope = fixture.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CareCoordinationDb>();
            db.PatientContexts.Add(new PatientContext(patient, recent, CareTier.High, now));
            var @case = Case.Open(patient, CaseReason.Alert(Guid.NewGuid(), patient, "Weight", Guid.NewGuid(), now), Priority.Urgent, now.AddDays(-10));
            @case.Close("alerts_resolved", now);
            db.Cases.Add(@case);
            var oldPatient = Guid.NewGuid();
            db.PatientContexts.Add(new PatientContext(oldPatient, old, CareTier.Low, now));
            db.Cases.Add(Case.Open(oldPatient, CaseReason.Alert(Guid.NewGuid(), oldPatient, "Glucose", Guid.NewGuid(), now), Priority.Low, now.AddDays(-400)));
            await db.SaveChangesAsync(ct);
        }

        using var client = fixture.App.CreateClient();
        var response = await client.GetAsync("/v1/journeys/sankey?days=365", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(ct);
        var view = await response.Content.ReadFromJsonAsync<SankeyView>(Harness.Json, ct);

        Assert.NotNull(view);
        Assert.Equal(JourneyFlows.Stages, view.Stages);
        Assert.Contains(view.Nodes, n => n.Id == $"programme:{recent}" && n.Value == 1);
        Assert.DoesNotContain(view.Nodes, n => n.Id == $"programme:{old}");
        Assert.Contains(view.Links, l => l.Source == $"programme:{recent}" && l.Target == "tier:High" && l.Value == 1);
        Assert.Contains(view.Paths, p => p.Nodes.SequenceEqual([$"programme:{recent}", "tier:High", "reason:Weight", "priority:Urgent", "contact:ClosedBeforeContact", "state:Closed: alerts_resolved"]) && p.Count == 1);
        Assert.Contains(view.Nodes, n => n.Id == "state:Closed: alerts_resolved");
        Assert.True(view.Cases >= 1);
        Assert.DoesNotContain(patient.ToString(), body);
        Assert.DoesNotMatch("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", body);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task A_window_outside_one_to_365_days_is_refused(int days)
    {
        using var client = fixture.App.CreateClient();
        var response = await client.GetAsync($"/v1/journeys/sankey?days={days}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
