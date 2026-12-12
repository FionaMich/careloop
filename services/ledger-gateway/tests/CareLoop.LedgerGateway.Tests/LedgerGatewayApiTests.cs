using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CareLoop.LedgerGateway.Api;
using CareLoop.LedgerGateway.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace CareLoop.LedgerGateway.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class LedgerGatewayApiTests(IntegrationFixture fixture)
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private async Task<bool> AllowedAsync(HttpClient client, Guid patient, string purpose = "referral", string recipient = "SpecialistClinicMSP") =>
        (await client.GetFromJsonAsync<ConsentCheck>($"/v1/consents/check?patientId={patient}&purpose={purpose}&recipient={recipient}", ct))!.Allowed;

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_002_consent_granted_through_the_gateway_stops_data_the_moment_it_is_revoked()
    {
        using var client = fixture.App.CreateClient();
        var patient = Guid.NewGuid();
        Assert.False(await AllowedAsync(client, patient)); // EC-LED-001, and a read never creates a salt

        (await client.PostAsJsonAsync("/v1/consents", new ConsentRequest(patient, "referral", "SpecialistClinicMSP"), ct)).EnsureSuccessStatusCode();
        Assert.True(await AllowedAsync(client, patient));
        Assert.False(await AllowedAsync(client, patient, "research"));

        (await client.PostAsJsonAsync("/v1/consents/revoke", new ConsentRequest(patient, "referral", "SpecialistClinicMSP"), ct)).EnsureSuccessStatusCode();
        Assert.False(await AllowedAsync(client, patient));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_009_deleting_the_salt_erases_the_link_so_no_consent_matches_the_patient_again()
    {
        using var client = fixture.App.CreateClient();
        var patient = Guid.NewGuid();
        (await client.PostAsJsonAsync("/v1/consents", new ConsentRequest(patient, "treatment", "PharmacyMSP"), ct)).EnsureSuccessStatusCode();
        Assert.True(await AllowedAsync(client, patient, "treatment", "PharmacyMSP"));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/v1/patients/{patient}/salt", ct)).StatusCode);

        Assert.False(await AllowedAsync(client, patient, "treatment", "PharmacyMSP"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/v1/patients/{patient}/salt", ct)).StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_010_the_patient_id_never_reaches_the_ledger_only_its_salted_hash()
    {
        using var client = fixture.App.CreateClient();
        var patient = Guid.NewGuid();
        var consent = await (await client.PostAsJsonAsync("/v1/consents", new ConsentRequest(patient, "imaging-review", "ImagingCentreMSP"), ct)).Content.ReadAsStringAsync(ct);
        var referral = await (await client.PostAsJsonAsync("/v1/referrals", new SendReferralRequest($"ref-{patient:N}", patient, "SpecialistClinicMSP", new string('c', 64)), ct)).Content.ReadAsStringAsync(ct);

        foreach (var written in new[] { consent, referral })
        {
            Assert.DoesNotContain(patient.ToString(), written, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(patient.ToString("N"), JsonDocument.Parse(written).RootElement.GetProperty("patientRef").GetString(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(
            JsonDocument.Parse(consent).RootElement.GetProperty("patientRef").GetString(),
            JsonDocument.Parse(referral).RootElement.GetProperty("patientRef").GetString());
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_VID_001_an_approval_without_a_verified_licence_presentation_never_reaches_the_ledger()
    {
        using var client = fixture.App.CreateClient();
        var resultId = $"res-{Guid.NewGuid():N}";
        var output = new string('4', 64);
        (await client.PostAsJsonAsync("/v1/provenance", new ProvenanceInput(resultId, "biosignals", new('1', 64), new('2', 64), new('3', 64), output), ct)).EnsureSuccessStatusCode();

        var refused = await client.PostAsJsonAsync($"/v1/provenance/{resultId}/approval", new ApproveRequest(new('6', 64), Guid.NewGuid().ToString()), ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.False((await client.GetFromJsonAsync<Verification>($"/v1/provenance/{resultId}/verify?outputHash={output}", ct))!.Approved);

        var credentials = fixture.App.Services.GetRequiredService<FakeClinicianCredentials>();
        var issued = await credentials.OfferIssuanceAsync(new ClinicianLicence(Guid.NewGuid(), "cardiologist", DateTimeOffset.UtcNow.AddYears(1)), ct);
        var presentation = await credentials.RequestPresentationAsync(ct);
        credentials.Present(presentation.RequestId, issued.RequestId);

        var approved = await client.PostAsJsonAsync($"/v1/provenance/{resultId}/approval", new ApproveRequest(new('6', 64), presentation.RequestId), ct);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.DoesNotContain(issued.RequestId, await approved.Content.ReadAsStringAsync(ct)); // only the credential id's hash is written
        Assert.True((await client.GetFromJsonAsync<Verification>($"/v1/provenance/{resultId}/verify?outputHash={output}", ct))!.Approved);

        // EC-VID-003: the same presentation cannot back a second approval
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/v1/provenance/{resultId}/approval", new ApproveRequest(new('6', 64), presentation.RequestId), ct)).StatusCode);
    }

    [Fact]
    public async Task a_rule_violation_answers_409_with_the_ledger_code()
    {
        using var client = fixture.App.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/consents", new ConsentRequest(Guid.NewGuid(), "marketing", "PharmacyMSP"), ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("invalid-argument", await response.Content.ReadAsStringAsync(ct));
    }
}
