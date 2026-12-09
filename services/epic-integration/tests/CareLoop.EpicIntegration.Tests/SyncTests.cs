using System.Net;
using CareLoop.EpicIntegration.Api;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CareLoop.EpicIntegration.Tests.Api;

namespace CareLoop.EpicIntegration.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class SyncTests(IntegrationFixture fixture)
{
    [Fact]
    public async Task Sync_reads_the_chart_stores_the_summary_and_publishes_the_counts()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);

        var response = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var view = await response.ReadSummaryAsync();
        Assert.Equal((patientId, epicId, false), (view.PatientId, view.EpicPatientId, view.Stale));
        Assert.Equal(2, view.Summary.Conditions.Count);
        Assert.Equal(2, view.Summary.Medications.Count);
        Assert.Equal(4, view.Summary.Vitals.Count);
        Assert.Equal(148m, Assert.Single(view.Summary.Vitals, v => v.Name == "BloodPressure").Systolic);
        Assert.Single(view.Summary.Allergies);

        var synced = await fixture.WaitForPublishedAsync<EpicSummarySynced>(patientId, Ct);
        Assert.Equal((epicId, 2, 2, 5), (synced.EpicPatientId, synced.ConditionCount, synced.MedicationCount, synced.ObservationCount));

        var stored = await fixture.QueryAsync(db => db.EpicSummaries.SingleAsync(s => s.PatientId == patientId, Ct));
        Assert.Equal("1", stored.EpicVersionId);
        var link = await fixture.QueryAsync(db => db.EpicLinks.SingleAsync(l => l.PatientId == patientId, Ct));
        Assert.NotNull(link.LastSyncedAt);
        Assert.NotNull(link.Watermark);

        var summary = await (await client.GetSummaryAsync(patientId)).ReadSummaryAsync();
        Assert.Equal(view.SyncedAt, summary.SyncedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Sync_and_summary_are_404_for_a_patient_without_a_link()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await client.SyncAsync(patientId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetSummaryAsync(patientId)).StatusCode);
    }

    [Fact]
    public async Task Polling_asks_only_for_changes_since_the_watermark_and_skips_the_full_read_when_nothing_changed()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);
        await client.SyncAsync(patientId);
        fixture.Epic.Read("/fhir/Condition", fixture.Epic.Fixture("synthetic-empty-bundle.json", epicId), ("patient", epicId), ("_lastUpdated", "*"));
        fixture.Epic.Read("/fhir/Observation", fixture.Epic.Fixture("synthetic-empty-bundle.json", epicId), ("patient", epicId), ("_lastUpdated", "*"));
        var before = await fixture.QueryAsync(db => db.EpicLinks.AsNoTracking().SingleAsync(l => l.PatientId == patientId, Ct));
        var fullReads = fixture.Epic.Calls("/fhir/MedicationRequest", $"patient={epicId}");

        await using var scope = fixture.App.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<EpicSync>().SyncIfChangedAsync(patientId, Ct);

        Assert.Null(result);
        Assert.Equal(1, fixture.Epic.Calls("/fhir/Condition", "_lastUpdated=gt"));
        Assert.Equal(1, fixture.Epic.Calls("/fhir/Observation", "_lastUpdated=gt"));
        Assert.Equal(fullReads, fixture.Epic.Calls("/fhir/MedicationRequest", $"patient={epicId}"));
        var after = await fixture.QueryAsync(db => db.EpicLinks.AsNoTracking().SingleAsync(l => l.PatientId == patientId, Ct));
        Assert.True(after.Watermark > before.Watermark);
    }
}
