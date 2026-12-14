using CareLoop.EpicIntegration.Infrastructure;
using Bundle = Hl7.Fhir.Model.Bundle;
using Condition = Hl7.Fhir.Model.Condition;
using Observation = Hl7.Fhir.Model.Observation;
using Patient = Hl7.Fhir.Model.Patient;
using Microsoft.Extensions.Options;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>
/// The backend app against the real Epic sandbox. Skipped unless EPIC_BACKEND_PRIVATE_KEY_PATH names the non-production
/// key, so CI and other machines never call fhir.epic.com. Camila Lopez is one of Epic's published synthetic test patients.
/// </summary>
public sealed class EpicSandboxLiveTests
{
    private const string TestPatient = "erXuFYUfucBZaryVksYEcMg3";

    [Fact]
    public async Task the_backend_app_reads_a_synthetic_sandbox_chart_with_no_sign_in()
    {
        var keyPath = Environment.GetEnvironmentVariable("EPIC_BACKEND_PRIVATE_KEY_PATH");
        Assert.SkipWhen(string.IsNullOrEmpty(keyPath), "EPIC_BACKEND_PRIVATE_KEY_PATH is not set; the live Epic sandbox test is opt-in.");
        var options = new EpicOptions
        {
            Backend = new EpicOptions.BackendOptions
            {
                ClientId = "afbfc2fd-efd5-409b-a0b2-94503664b34f",
                JwksUrl = "https://raw.githubusercontent.com/FionaMich/careloop/48ca35276edb2507df50fde43cd3de34c5c1a3dd/.well-known/epic-jwks-nonprod.json",
                KeyId = "fLRJSPTgF3UIp5aPg6g86Pjvr7F8ZcRnUxexNW4uiCw",
                PrivateKeyPath = keyPath!,
            },
        };
        var backend = new BackendTokenClient(new Factory(), Options.Create(options), TimeProvider.System);
        var fhir = new EpicFhirClient(new HttpClient());
        var baseUri = new Uri(options.Backend.FhirBaseUrl);
        var ct = TestContext.Current.CancellationToken;

        var token = await backend.GetAccessTokenAsync(ct);
        var patient = await fhir.ReadAsync<Patient>(baseUri, token, $"Patient/{TestPatient}", ct);
        var conditions = await fhir.ReadAsync<Bundle>(baseUri, token, $"Condition?patient={TestPatient}&category=problem-list-item", ct);
        var vitals = await fhir.ReadAsync<Bundle>(baseUri, token, $"Observation?patient={TestPatient}&category=vital-signs&_count=5", ct);

        Assert.Equal(TestPatient, patient.Id);
        Assert.NotEmpty(conditions.Entry);
        Assert.NotEmpty(vitals.Entry);
        TestContext.Current.SendDiagnosticMessage(
            $"Epic sandbox, no sign-in: Patient read OK; {conditions.Entry.Count(e => e.Resource is Condition)} problem-list Condition(s), {vitals.Entry.Count(e => e.Resource is Observation)} vital-sign Observation(s).");
    }

    private sealed class Factory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
