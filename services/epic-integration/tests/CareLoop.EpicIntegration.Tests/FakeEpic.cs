using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>
/// Epic's sandbox as a WireMock server serving the recorded-shape fixtures in <c>fixtures/epic</c>. Each test registers
/// its own Epic patient id, so tests share one server without sharing state. Nothing here ever calls fhir.epic.com.
/// </summary>
public sealed class FakeEpic : IDisposable
{
    public const string FhirJson = "application/fhir+json";

    public WireMockServer Server { get; } = WireMockServer.Start();

    public FakeEpic()
    {
        Server.Given(Request.Create().WithPath("/fhir/.well-known/smart-configuration").UsingGet())
            .RespondWith(Json(Fixture("synthetic-smart-configuration.json")));
        Server.Given(Request.Create().WithPath("/oauth2/backend-token").UsingPost().WithBody(new WildcardMatcher("*grant_type=client_credentials*")))
            .RespondWith(Json("""{"access_token":"synthetic-backend-access","token_type":"Bearer","expires_in":3600}"""));
    }

    /// <summary>The token endpoint CareLoop's backend app (no sign-in) uses; kept apart from the SMART one so their counts stay separate.</summary>
    public string BackendTokenUrl => $"{Server.Url}/oauth2/backend-token";

    public int BackendTokenRequests() => Server.LogEntries.Count(e => e.RequestMessage!.Path == "/oauth2/backend-token");

    /// <summary>The SMART <c>iss</c>: the FHIR base URL.</summary>
    public string Issuer => $"{Server.Url}/fhir";

    public static string AccessToken(string epicPatientId) => $"synthetic-access-{epicPatientId}";

    public static string RefreshToken(string epicPatientId) => $"synthetic-refresh-{epicPatientId}";

    public static string Code(string epicPatientId) => $"synthetic-code-{epicPatientId}";

    /// <summary>Default mappings sit at this priority so a test's override (priority 1) wins; WireMock treats a lower value as higher priority.</summary>
    public const int DefaultPriority = 10;

    /// <summary>
    /// A patient whose code exchange, refresh and five reads all succeed. Without <paramref name="tokenNamesPatient"/> the
    /// token response names no patient, as in a provider standalone launch.
    /// </summary>
    public string NewPatient(bool tokenNamesPatient = true)
    {
        var id = "eSyn" + Guid.NewGuid().ToString("N")[..16];
        if (tokenNamesPatient)
        {
            ExchangeCodeFor(id);
        }
        else
        {
            ExchangeCodeWithoutPatientFor(id);
        }

        RefreshFor(id, AccessToken(id));
        Register($"/fhir/Patient/{id}", Fixture("synthetic-patient.json", id), DefaultPriority);
        Register("/fhir/Condition", Fixture("synthetic-condition-bundle.json", id), DefaultPriority, ("patient", id), ("category", "problem-list-item"));
        Register("/fhir/MedicationRequest", Fixture("synthetic-medicationrequest-bundle.json", id), DefaultPriority, ("patient", id), ("status", "active"));
        Register("/fhir/Observation", Fixture("synthetic-observation-bundle.json", id), DefaultPriority, ("patient", id), ("category", "vital-signs"));
        Register("/fhir/AllergyIntolerance", Fixture("synthetic-allergyintolerance-bundle.json", id), DefaultPriority, ("patient", id));
        return id;
    }

    public void ExchangeCodeFor(string id) => Server
        .Given(Request.Create().WithPath("/oauth2/token").UsingPost().WithBody(new WildcardMatcher($"*code={Code(id)}*")))
        .RespondWith(Json(Fixture("synthetic-token-response.json", id, access: AccessToken(id), refresh: RefreshToken(id))));

    private void ExchangeCodeWithoutPatientFor(string id)
    {
        var token = System.Text.Json.Nodes.JsonNode.Parse(Fixture("synthetic-token-response.json", id, access: AccessToken(id), refresh: RefreshToken(id)))!.AsObject();
        token.Remove("patient");
        Server.Given(Request.Create().WithPath("/oauth2/token").UsingPost().WithBody(new WildcardMatcher($"*code={Code(id)}*")))
            .RespondWith(Json(token.ToJsonString()));
    }

    /// <summary>Epic refusing a read the token does not cover.</summary>
    public void Forbid(string path) => Server.Given(Get(path)).AtPriority(1).RespondWith(Json("{}", 403));

    public void RefreshFor(string id, string newAccessToken) => Server
        .Given(Request.Create().WithPath("/oauth2/token").UsingPost().WithBody(new WildcardMatcher($"*refresh_token={RefreshToken(id)}*")))
        .RespondWith(Json(Fixture("synthetic-token-response.json", id, access: newAccessToken, refresh: RefreshToken(id))));

    /// <summary>A GET matcher on path and query; a value of "*" only requires the parameter to be present.</summary>
    public static IRequestBuilder Get(string path, params (string Name, string Value)[] query)
    {
        var request = Request.Create().WithPath(path).UsingGet();
        foreach (var (name, value) in query)
        {
            request = value == "*" ? request.WithParam(name) : request.WithParam(name, value);
        }

        return request;
    }

    /// <summary>A test's override of a default read: it wins over NewPatient's mapping for the same request.</summary>
    public void Read(string path, string body, params (string Name, string Value)[] query) => Register(path, body, 1, query);

    private void Register(string path, string body, int priority, params (string Name, string Value)[] query) =>
        Server.Given(Get(path, query)).AtPriority(priority).RespondWith(Json(body));

    public static IResponseBuilder Json(string body, int status = 200) =>
        Response.Create().WithStatusCode(status).WithHeader("Content-Type", FhirJson).WithBody(body);

    public IResponseBuilder Outcome(int status) => Json(Fixture($"operationoutcome-{status}.json"), status);

    public int Calls(string path, string? containing = null) => Server.LogEntries.Count(e =>
        e.RequestMessage!.Path == path && (containing is null || (e.RequestMessage!.RawQuery ?? "").Contains(containing)));

    public IEnumerable<string> TokenRequestBodies() => Server.LogEntries
        .Where(e => e.RequestMessage!.Path == "/oauth2/token")
        .Select(e => e.RequestMessage!.Body ?? "");

    public string Fixture(string name, string patient = "", string version = "1", string newPatient = "", string access = "", string refresh = "") =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "epic", name))
            .Replace("{{BASE}}", Server.Url)
            .Replace("{{PATIENT}}", patient)
            .Replace("{{NEW}}", newPatient)
            .Replace("{{VERSION}}", version)
            .Replace("{{ACCESS}}", access)
            .Replace("{{REFRESH}}", refresh);

    public void Dispose() => Server.Dispose();
}
