using System.Net;
using System.Net.Http.Json;
using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Contracts;
using CareLoop.CareCoordination.Domain;
using CareLoop.Platform.Logging;
using Npgsql;

namespace CareLoop.CareCoordination.Tests;

public sealed class CaseWorkflowTests(IntegrationFixture fixture)
{
    private readonly Harness harness = new(fixture);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AlertRaised Alert(Guid patient, string kind) => new(Guid.NewGuid(), patient, kind, Guid.NewGuid(), Guid.NewGuid());

    [Fact]
    public async Task The_worklist_puts_Daniel_above_Ruth_above_Amina_with_the_reason_behind_each_flag()
    {
        var suffix = Guid.NewGuid().ToString("N");
        await harness.SendAsync(Personas.Events(suffix, DateTimeOffset.UtcNow));

        var all = await Harness.EventuallyAsync(
            async () => (await harness.WorklistAsync("")).Where(c => c.PatientId == Personas.Daniel || c.PatientId == Personas.Ruth || c.PatientId == Personas.Amina).ToList(),
            cases => cases.Count == 3,
            "all three persona cases on the worklist");

        Assert.Equal([Personas.Daniel, Personas.Ruth, Personas.Amina], all.Select(c => c.PatientId));
        Assert.Equal([Priority.Urgent, Priority.High, Priority.Low], all.Select(c => c.Priority));
        Assert.All(all, c => Assert.Equal(ReasonKind.AlertRaised, Assert.Single(c.Reasons).Kind));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_COORD_001_alert_for_open_case_updates_it()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        var second = Alert(patient, "BloodPressure");
        await harness.SendAsync(new PatientEnrolled(patient, programme, "Low", DateTimeOffset.UtcNow), Alert(patient, "Glucose"));
        var opened = await harness.CaseForAsync(programme, patient, _ => true, "the first alert opens a case");

        await harness.SendAsync(second);
        var updated = await harness.CaseForAsync(programme, patient, c => c.Reasons.Count == 2, "the second alert joins the open case");

        Assert.Equal(opened.Id, updated.Id);
        Assert.Equal(Priority.Low, opened.Priority);
        Assert.Equal(Priority.Medium, updated.Priority);
        Assert.Single(await harness.WorklistAsync($"programme={programme}"));
        Assert.Single(CaseEventsHandler.Seen.OfType<CaseOpened>(), e => e.CaseId == opened.Id);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_COORD_002_closed_alert_cannot_be_acknowledged()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        var closing = Alert(patient, "BloodPressure");
        await harness.SendAsync(new PatientEnrolled(patient, programme, "High", DateTimeOffset.UtcNow), closing, Alert(patient, "Weight"));
        await harness.CaseForAsync(programme, patient, c => c.Reasons.Count == 2, "both alerts on the case");
        await harness.SendAsync(new AlertClosed(closing.AlertId, patient));
        var current = await harness.CaseForAsync(programme, patient, c => c.Reasons.Any(r => r.AlertClosed), "the alert closes");
        var closedReason = current.Reasons.Single(r => r.SourceId == closing.AlertId);
        var openReason = current.Reasons.Single(r => r.SourceId != closing.AlertId);

        using var client = harness.Client();
        var refused = await client.PostAsync($"/v1/cases/{current.Id}/reasons/{closedReason.Id}/acknowledge", null, Ct);
        var accepted = await client.PostAsync($"/v1/cases/{current.Id}/reasons/{openReason.Id}/acknowledge", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("alert_already_closed", await refused.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MSG_001_duplicate_event_is_applied_once()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        var alert = Alert(patient, "Weight");
        var marker = Guid.NewGuid();
        await harness.SendAsync(new PatientEnrolled(patient, programme, "Medium", DateTimeOffset.UtcNow), alert, alert);
        // The inbox listener is sequential, so once the marker's case exists both copies of the alert have been handled.
        await harness.SendAsync(new PatientEnrolled(marker, programme, "Medium", DateTimeOffset.UtcNow), Alert(marker, "Weight"));
        await harness.CaseForAsync(programme, marker, _ => true, "the marker case, sent after the duplicate");

        var onlyCase = await harness.CaseForAsync(programme, patient, _ => true, "the case");

        Assert.Single(onlyCase.Reasons);
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync(Ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM processed_events WHERE event_id = @id", connection);
        count.Parameters.AddWithValue("id", alert.EventId);
        Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Closing_the_last_open_alert_closes_the_case_and_publishes_CaseClosed()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        var alert = Alert(patient, "BloodPressure");
        await harness.SendAsync(new PatientEnrolled(patient, programme, "High", DateTimeOffset.UtcNow), alert);
        var opened = await harness.CaseForAsync(programme, patient, _ => true, "case opened");

        await harness.SendAsync(new AlertClosed(alert.AlertId, patient));
        var closed = await harness.CaseForAsync(programme, patient, c => c.State == CaseState.Closed, "case closes with its last alert");

        Assert.NotNull(closed.ClosedAt);
        Assert.Equal("alerts_resolved", closed.OutcomeCode);
        await Harness.EventuallyAsync(() => Task.FromResult(CaseEventsHandler.Seen.OfType<CaseClosed>().Any(e => e.CaseId == opened.Id)), seen => seen, "CaseClosed published");
        Assert.Empty(await harness.WorklistAsync($"programme={programme}"));
    }

    [Fact]
    public async Task A_new_alert_after_the_case_closed_opens_a_fresh_case()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        var first = Alert(patient, "Weight");
        await harness.SendAsync(new PatientEnrolled(patient, programme, "Medium", DateTimeOffset.UtcNow), first);
        var firstCase = await harness.CaseForAsync(programme, patient, _ => true, "first case");
        await harness.SendAsync(new AlertClosed(first.AlertId, patient));
        await harness.CaseForAsync(programme, patient, c => c.State == CaseState.Closed, "first case closed");

        await harness.SendAsync(Alert(patient, "Weight"));
        var open = await Harness.EventuallyAsync(() => harness.WorklistAsync($"programme={programme}"), l => l.Count == 1, "second case open");

        Assert.NotEqual(firstCase.Id, open.Single().Id);
    }

    [Fact]
    public async Task Assigning_and_closing_a_case_work_and_a_closed_case_refuses_both()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        await harness.SendAsync(new PatientEnrolled(patient, programme, "High", DateTimeOffset.UtcNow), Alert(patient, "Weight"));
        var opened = await harness.CaseForAsync(programme, patient, _ => true, "case opened");
        using var client = harness.Client();

        var assigned = await client.PostAsJsonAsync($"/v1/cases/{opened.Id}/assign", new { staffId = "staff-17" }, Ct);
        var afterAssign = await client.GetFromJsonAsync<CaseView>($"/v1/cases/{opened.Id}", Harness.Json, Ct);
        var closed = await client.PostAsJsonAsync($"/v1/cases/{opened.Id}/close", new { outcomeCode = "clinician_reviewed" }, Ct);
        var closedAgain = await client.PostAsJsonAsync($"/v1/cases/{opened.Id}/close", new { outcomeCode = "clinician_reviewed" }, Ct);
        var assignClosed = await client.PostAsJsonAsync($"/v1/cases/{opened.Id}/assign", new { staffId = "staff-18" }, Ct);
        var missing = await client.GetAsync($"/v1/cases/{Guid.NewGuid()}", Ct);
        var blank = await client.PostAsJsonAsync($"/v1/cases/{opened.Id}/close", new { outcomeCode = " " }, Ct);

        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal((CaseState.InProgress, "staff-17"), (afterAssign!.State, afterAssign.AssignedTo));
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, closedAgain.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, assignClosed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Single(CaseEventsHandler.Seen.OfType<CaseClosed>(), e => e.CaseId == opened.Id && e.OutcomeCode == "clinician_reviewed");
    }

    [Fact]
    public async Task An_alert_that_arrives_before_enrolment_is_reprioritised_when_the_tier_is_known()
    {
        var programme = Harness.NewProgramme();
        var patient = Guid.NewGuid();
        await harness.SendAsync(Alert(patient, "BloodPressure"));
        var before = await Harness.EventuallyAsync(() => harness.WorklistAsync(""), l => l.Any(c => c.PatientId == patient), "case opened without context");
        Assert.Equal(Priority.High, before.Single(c => c.PatientId == patient).Priority);

        await harness.SendAsync(new PatientEnrolled(patient, programme, "High", DateTimeOffset.UtcNow));
        var after = await harness.CaseForAsync(programme, patient, c => c.Priority == Priority.Urgent, "priority raised once the tier arrives");

        Assert.Equal(CareTier.High, after.Tier);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_GOV_002_events_for_the_canary_patient_leave_no_canary_value_in_logs_or_responses()
    {
        var programme = Harness.NewProgramme();
        var patient = new Guid("c0000000-0000-0000-0000-000000000001");
        await harness.SendAsync(new PatientEnrolled(patient, programme, "High", DateTimeOffset.UtcNow), Alert(patient, "BloodPressure"));
        var seen = await harness.CaseForAsync(programme, patient, _ => true, "canary case opened");

        using var client = harness.Client();
        var body = await client.GetStringAsync($"/v1/cases/{seen.Id}", Ct);

        var logs = fixture.ExportedLogs.Where(l => l.Contains(patient.ToString())).ToList();
        Assert.NotEmpty(logs);
        Assert.All(Canary.Values, canary =>
        {
            Assert.DoesNotContain(canary, body, StringComparison.OrdinalIgnoreCase);
            Assert.All(fixture.ExportedLogs, line => Assert.DoesNotContain(canary, line, StringComparison.OrdinalIgnoreCase));
        });
    }
}
