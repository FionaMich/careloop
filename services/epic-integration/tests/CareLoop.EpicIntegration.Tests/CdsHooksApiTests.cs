using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CareLoop.EpicIntegration.Api;
using Hl7.Fhir.Model;
using Task = System.Threading.Tasks.Task;
using Hl7.Fhir.Serialization;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>The CDS Hooks endpoints end to end: the service, its JWT check and the fake Epic FHIR server.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class CdsHooksApiTests(IntegrationFixture fixture)
{
    private static readonly JsonSerializerOptions FhirJson = new JsonSerializerOptions().ForFhir(ModelInfo.ModelInspector);
    private const string Discovery = IntegrationFixture.CdsBaseUrl + "/cds-services";
    private const string Service = Discovery + "/" + CdsHooksApi.ServiceId;

    [Fact]
    public async Task discovery_without_the_ehr_jwt_is_refused()
    {
        using var client = fixture.Client();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/cds-services", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task discovery_lists_the_care_gap_service_with_its_prefetch_templates()
    {
        using var client = Signed(Discovery);

        var body = await client.GetFromJsonAsync<JsonObject>("/cds-services", TestContext.Current.CancellationToken);

        var service = Assert.Single(body!["services"]!.AsArray())!;
        Assert.Equal("patient-view", (string?)service["hook"]);
        Assert.Equal(CdsHooksApi.ServiceId, (string?)service["id"]);
        Assert.Equal("Patient/{{context.patientId}}", (string?)service["prefetch"]!["patient"]);
    }

    [Fact]
    public async Task a_hypertensive_patient_without_a_recent_blood_pressure_gets_one_warning_card_with_a_smart_link()
    {
        var epicId = NewId();
        using var client = Signed(Service);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", Hook(epicId, Prefetch(epicId, "38341003")), TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        var card = Assert.Single((await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken))!["cards"]!.AsArray())!;
        Assert.Equal("Hypertension: no blood pressure recorded in the last 90 days", (string?)card["summary"]);
        Assert.Equal("warning", (string?)card["indicator"]);
        Assert.Equal("CareLoop care-gap rules", (string?)card["source"]!["label"]);
        Assert.Equal("smart", (string?)card["links"]![0]!["type"]);
        Assert.Contains("Synthetic data", (string?)card["detail"]);
    }

    [Fact]
    public async Task the_service_logs_the_hook_instance_and_never_the_patient()
    {
        var epicId = NewId();
        using var client = Signed(Service);

        (await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", Hook(epicId, Prefetch(epicId, "38341003")), TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        Assert.DoesNotContain(fixture.ExportedLogs, line => line.Contains(epicId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task missing_prefetch_is_read_from_the_allow_listed_fhir_server_with_the_hook_access_token()
    {
        var epicId = NewId();
        var (patient, conditions, observations) = Resources(epicId, "38341003");
        fixture.Epic.Read($"/fhir/Patient/{epicId}", patient);
        fixture.Epic.Read("/fhir/Condition", conditions, ("patient", epicId));
        fixture.Epic.Read("/fhir/Observation", observations, ("patient", epicId));
        using var client = Signed(Service);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", Hook(epicId, prefetch: null, fhirServer: fixture.Epic.Issuer, token: "synthetic-hook-token"), TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Single((await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken))!["cards"]!.AsArray());
        Assert.Equal(1, fixture.Epic.Calls($"/fhir/Patient/{epicId}"));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_002_incomplete_prefetch_without_fhir_authorization_is_412()
    {
        var epicId = NewId();
        using var client = Signed(Service);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", Hook(epicId, prefetch: null), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_003_a_fhir_server_that_is_not_allow_listed_is_never_called()
    {
        var epicId = NewId();
        var before = fixture.Epic.Server.LogEntries.Count();
        using var client = Signed(Service);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}",
            Hook(epicId, prefetch: null, fhirServer: $"{fixture.Epic.Server.Url}/other-fhir", token: "synthetic-hook-token"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal(before, fixture.Epic.Server.LogEntries.Count());
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_009_a_prefetched_patient_who_is_not_the_patient_in_context_is_412_with_no_cards()
    {
        var epicId = NewId();
        using var client = Signed(Service);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", Hook(epicId, Prefetch(NewId(), "38341003")), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
    }

    [Fact]
    public async Task a_malformed_hook_request_is_a_validation_problem()
    {
        using var client = Signed(Service);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", new { hook = "order-sign", hookInstance = "nope", context = new { patientId = "../Patient/x" } }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_001_a_token_minted_for_discovery_cannot_call_the_service()
    {
        var epicId = NewId();
        using var client = Signed(Discovery);

        var response = await client.PostAsJsonAsync($"/cds-services/{CdsHooksApi.ServiceId}", Hook(epicId, Prefetch(epicId, "38341003")), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private HttpClient Signed(string audience)
    {
        var client = fixture.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fixture.CdsKey.Sign(audience: audience, jku: fixture.CdsJwksUrl));
        return client;
    }

    private static string NewId() => "eSynCds" + Guid.NewGuid().ToString("N")[..12];

    private static object Hook(string epicId, Dictionary<string, JsonNode?>? prefetch, string? fhirServer = null, string? token = null) => new
    {
        hook = "patient-view",
        hookInstance = Guid.NewGuid().ToString(),
        fhirServer,
        fhirAuthorization = token is null ? null : new { access_token = token, token_type = "Bearer", scope = "patient/*.read", expires_in = 300, subject = "careloop" },
        context = new { userId = "Practitioner/eSynClinician", patientId = epicId },
        prefetch,
    };

    private static Dictionary<string, JsonNode?> Prefetch(string epicId, string snomed)
    {
        var (patient, conditions, observations) = Resources(epicId, snomed);
        return new() { ["patient"] = JsonNode.Parse(patient), ["conditions"] = JsonNode.Parse(conditions), ["observations"] = JsonNode.Parse(observations) };
    }

    private static (string Patient, string Conditions, string Observations) Resources(string epicId, string snomed)
    {
        var condition = new Condition
        {
            Subject = new ResourceReference($"Patient/{epicId}"),
            ClinicalStatus = new CodeableConcept("http://terminology.hl7.org/CodeSystem/condition-clinical", "active"),
            Code = new CodeableConcept("http://snomed.info/sct", snomed),
        };
        return (
            JsonSerializer.Serialize(new Patient { Id = epicId }, FhirJson),
            JsonSerializer.Serialize(new Bundle { Type = Bundle.BundleType.Searchset, Entry = [new Bundle.EntryComponent { Resource = condition }] }, FhirJson),
            JsonSerializer.Serialize(new Bundle { Type = Bundle.BundleType.Searchset }, FhirJson));
    }
}
