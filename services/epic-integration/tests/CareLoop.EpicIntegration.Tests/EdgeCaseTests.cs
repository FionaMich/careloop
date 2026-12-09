using System.Net;
using System.Text.Json;
using CareLoop.EpicIntegration.Api;
using Microsoft.EntityFrameworkCore;
using WireMock.RequestBuilders;
using static CareLoop.EpicIntegration.Tests.Api;

namespace CareLoop.EpicIntegration.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class EdgeCaseTests(IntegrationFixture fixture)
{
    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_001_epic_outage_during_sync_is_503_and_the_last_good_summary_stays_readable_marked_stale()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);
        var good = await (await client.SyncAsync(patientId)).ReadSummaryAsync();
        // Epic falls over after the first sync: every Observation read for this patient now answers 500.
        fixture.Epic.Server.Given(FakeEpic.Get("/fhir/Observation", ("patient", epicId), ("category", "vital-signs"))).AtPriority(1).RespondWith(fixture.Epic.Outcome(500));
        var observationReads = fixture.Epic.Calls("/fhir/Observation", $"patient={epicId}");

        var failed = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal("Epic unavailable", (await failed.ReadProblemAsync()).GetProperty("title").GetString());
        Assert.Equal(observationReads + 4, fixture.Epic.Calls("/fhir/Observation", $"patient={epicId}"));
        var summary = await (await client.GetSummaryAsync(patientId)).ReadSummaryAsync();
        Assert.True(summary.Stale);
        Assert.Equal(good.SyncedAt, summary.SyncedAt, TimeSpan.FromMilliseconds(1));
        Assert.Equal(JsonSerializer.Serialize(good.Summary), JsonSerializer.Serialize(summary.Summary));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_002_a_merged_patient_repoints_the_link_to_the_survivor_and_publishes_once()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var survivor = fixture.Epic.NewPatient();
        var merged = fixture.Epic.NewPatient();
        fixture.Epic.Read($"/fhir/Patient/{merged}", fixture.Epic.Fixture("synthetic-patient-merged.json", merged, newPatient: survivor));
        await client.LinkAsync(fixture, patientId, merged);

        var first = await (await client.SyncAsync(patientId)).ReadSummaryAsync();
        var second = await (await client.SyncAsync(patientId)).ReadSummaryAsync();

        Assert.Equal(survivor, first.EpicPatientId);
        Assert.Equal(survivor, second.EpicPatientId);
        var link = await fixture.QueryAsync(db => db.EpicLinks.SingleAsync(l => l.PatientId == patientId, Ct));
        Assert.Equal(survivor, link.EpicPatientId);
        var mergedEvent = await fixture.WaitForPublishedAsync<EpicPatientMerged>(patientId, Ct);
        Assert.Equal((merged, survivor), (mergedEvent.PreviousEpicPatientId, mergedEvent.EpicPatientId));
        await fixture.WaitForPublishedAsync<EpicSummarySynced>(patientId, Ct);
        Assert.Single(fixture.Published.OfType<EpicPatientMerged>(), e => e.PatientId == patientId);
        Assert.Equal(1, fixture.Epic.Calls($"/fhir/Patient/{merged}"));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_003_an_expired_access_token_is_refreshed_once_and_the_read_succeeds()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);
        var refreshed = FakeEpic.AccessToken(epicId) + "-refreshed";
        fixture.Epic.RefreshFor(epicId, refreshed);
        // The first access token no longer works; the refreshed one does.
        fixture.Epic.Server.Given(Request.Create().WithPath($"/fhir/Patient/{epicId}").UsingGet().WithHeader("Authorization", $"Bearer {FakeEpic.AccessToken(epicId)}"))
            .AtPriority(1).RespondWith(fixture.Epic.Outcome(401));

        var response = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, fixture.Epic.TokenRequestBodies().Count(b => b.Contains($"refresh_token={FakeEpic.RefreshToken(epicId)}")));
        Assert.Equal(3, fixture.Epic.Calls($"/fhir/Patient/{epicId}"));
        var bearers = fixture.Epic.Server.LogEntries.Where(e => e.RequestMessage!.Path == "/fhir/Condition" && (e.RequestMessage!.RawQuery ?? "").Contains(epicId))
            .Select(e => e.RequestMessage!.Headers!["Authorization"].First());
        Assert.All(bearers, b => Assert.Equal($"Bearer {refreshed}", b));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_003_a_second_401_after_the_refresh_is_a_401_problem_with_no_retry_storm()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);
        // Epic refuses every token for this patient, including the refreshed one.
        fixture.Epic.Server.Given(Request.Create().WithPath($"/fhir/Patient/{epicId}").UsingGet()).AtPriority(1).RespondWith(fixture.Epic.Outcome(401));

        var response = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Epic sign-in expired", (await response.ReadProblemAsync()).GetProperty("title").GetString());
        Assert.Equal(1, fixture.Epic.TokenRequestBodies().Count(b => b.Contains($"refresh_token={FakeEpic.RefreshToken(epicId)}")));
        Assert.Equal(2, fixture.Epic.Calls($"/fhir/Patient/{epicId}"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetSummaryAsync(patientId)).StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_004_a_patient_version_change_between_read_and_read_back_triggers_exactly_one_re_read()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        // Patient is version 1 on the first read, version 2 from the read-back onwards.
        fixture.Epic.Server.Given(Request.Create().WithPath($"/fhir/Patient/{epicId}").UsingGet()).AtPriority(1)
            .InScenario($"version-{epicId}").WillSetStateTo("changed")
            .RespondWith(FakeEpic.Json(fixture.Epic.Fixture("synthetic-patient.json", epicId, version: "1")));
        fixture.Epic.Server.Given(Request.Create().WithPath($"/fhir/Patient/{epicId}").UsingGet()).AtPriority(1)
            .InScenario($"version-{epicId}").WhenStateIs("changed").WillSetStateTo("changed")
            .RespondWith(FakeEpic.Json(fixture.Epic.Fixture("synthetic-patient.json", epicId, version: "2")));
        await client.LinkAsync(fixture, patientId, epicId);

        var response = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, fixture.Epic.Calls("/fhir/Condition", $"patient={epicId}"));
        Assert.Equal(3, fixture.Epic.Calls($"/fhir/Patient/{epicId}"));
        var stored = await fixture.QueryAsync(db => db.EpicSummaries.SingleAsync(s => s.PatientId == patientId, Ct));
        Assert.Equal("2", stored.EpicVersionId);
    }
}
