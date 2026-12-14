using System.Net;
using System.Net.Http.Json;
using CareLoop.EpicIntegration.Api;
using Microsoft.EntityFrameworkCore;
using WireMock.RequestBuilders;
using static CareLoop.EpicIntegration.Tests.Api;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>SMART Backend Services: a patient linked and synced with CareLoop's own backend token, no Epic sign-in.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class BackendServicesTests(IntegrationFixture fixture)
{
    [Fact]
    public async Task a_backend_link_syncs_the_chart_with_the_backend_token_and_stores_no_Epic_token()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();

        var linked = await client.PostAsJsonAsync($"/v1/patients/{patientId}/epic/backend-link", new { epicPatientId = epicId }, Ct);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        var sync = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.OK, sync.StatusCode);
        var view = await sync.ReadSummaryAsync();
        Assert.Equal((epicId, 2, 2), (view.EpicPatientId, view.Summary.Conditions.Count, view.Summary.Medications.Count));
        var bearers = fixture.Epic.Server.LogEntries.Where(e => e.RequestMessage!.Path == "/fhir/Condition" && (e.RequestMessage!.RawQuery ?? "").Contains(epicId))
            .Select(e => e.RequestMessage!.Headers!["Authorization"].First());
        Assert.All(bearers, b => Assert.Equal("Bearer synthetic-backend-access", b));
        var link = await fixture.QueryAsync(db => db.EpicLinks.SingleAsync(l => l.PatientId == patientId, Ct));
        Assert.DoesNotContain("synthetic-backend-access", link.ProtectedTokens);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_007_a_backend_link_to_a_patient_Epic_does_not_return_is_refused_and_nothing_is_linked()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        fixture.Epic.Server.Given(FakeEpic.Get("/fhir/Patient/eSynUnknown")).AtPriority(1).RespondWith(fixture.Epic.Outcome(404));

        var refused = await client.PostAsJsonAsync($"/v1/patients/{patientId}/epic/backend-link", new { epicPatientId = "eSynUnknown" }, Ct);
        var malformed = await client.PostAsJsonAsync($"/v1/patients/{patientId}/epic/backend-link", new { epicPatientId = "../Patient?x=1" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("Epic did not confirm the patient", (await refused.ReadProblemAsync()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.False(await fixture.QueryAsync(db => db.EpicLinks.AnyAsync(l => l.PatientId == patientId, Ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_008_a_backend_token_Epic_refuses_mid_sync_is_replaced_once_and_the_sync_succeeds()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.PostAsJsonAsync($"/v1/patients/{patientId}/epic/backend-link", new { epicPatientId = epicId }, Ct);
        // The next Patient read answers 401 once, as when Epic revokes a token before its expiry.
        fixture.Epic.Server.Given(Request.Create().WithPath($"/fhir/Patient/{epicId}").UsingGet())
            .InScenario($"revoked-{epicId}").WillSetStateTo("renewed").AtPriority(1).RespondWith(fixture.Epic.Outcome(401));
        var tokenRequests = fixture.Epic.BackendTokenRequests();

        var sync = await client.SyncAsync(patientId);

        Assert.Equal(HttpStatusCode.OK, sync.StatusCode);
        Assert.Equal(tokenRequests + 1, fixture.Epic.BackendTokenRequests());
    }
}
