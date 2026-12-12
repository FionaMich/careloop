using System.Net;
using System.Net.Http.Json;
using CareLoop.EpicIntegration.Api;
using CareLoop.EpicIntegration.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using static CareLoop.EpicIntegration.Tests.Api;

namespace CareLoop.EpicIntegration.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class SmartLaunchTests(IntegrationFixture fixture)
{
    [Fact]
    public async Task EHR_launch_redirects_to_the_discovered_authorize_endpoint_with_PKCE_S256_and_the_launch_token()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();

        var response = await client.GetAsync($"/v1/smart/authorize?patientId={patientId}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}&launch=xyz123", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal($"{fixture.Epic.Server.Url}/oauth2/authorize", location.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("synthetic-client-id", query["client_id"]);
        Assert.Equal("http://localhost:5173/smart/callback", query["redirect_uri"]);
        Assert.Equal(fixture.Epic.Issuer, query["aud"]);
        Assert.Equal("xyz123", query["launch"]);
        Assert.StartsWith("launch openid fhirUser offline_access ", query["scope"].ToString());
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(43, query["code_challenge"].ToString().Length);
        var session = await fixture.QueryAsync(db => db.SmartSessions.SingleAsync(s => s.State == query["state"].ToString(), Ct));
        Assert.Equal(patientId, session.PatientId);
    }

    [Fact]
    public async Task Standalone_launch_without_a_launch_token_omits_the_launch_scope()
    {
        using var client = fixture.Client();

        var response = await client.GetAsync($"/v1/smart/authorize?patientId={Guid.NewGuid()}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}", Ct);

        var query = QueryHelpers.ParseQuery(response.Headers.Location!.Query);
        Assert.False(query.ContainsKey("launch"));
        Assert.StartsWith("openid fhirUser offline_access ", query["scope"].ToString());
    }

    [Fact]
    public async Task Authorize_without_a_patient_or_issuer_is_a_400_naming_the_field()
    {
        using var client = fixture.Client();

        var response = await client.GetAsync("/v1/smart/authorize?iss=not-a-url", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.True(problem.GetProperty("errors").TryGetProperty("patientId", out _));
        Assert.True(problem.GetProperty("errors").TryGetProperty("iss", out _));
    }

    [Fact]
    public async Task Callback_exchanges_the_code_with_the_sessions_verifier_and_links_the_sessions_patient()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={patientId}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}", Ct);
        var query = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query);

        var callback = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={query["state"]}", Ct);

        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        var link = (await callback.Content.ReadFromJsonAsync<LinkView>(Json, Ct))!;
        Assert.Equal((patientId, epicId, fixture.Epic.Issuer + "/"), (link.PatientId, link.EpicPatientId, link.EpicBaseUrl));

        var body = Assert.Single(fixture.Epic.TokenRequestBodies(), b => b.Contains($"code={FakeEpic.Code(epicId)}"));
        var form = QueryHelpers.ParseQuery(body);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal(query["code_challenge"].ToString(), Pkce.Challenge(form["code_verifier"].ToString()));
        Assert.Equal("http://localhost:5173/smart/callback", form["redirect_uri"]);

        var stored = await fixture.QueryAsync(db => db.EpicLinks.SingleAsync(l => l.PatientId == patientId, Ct));
        Assert.DoesNotContain(FakeEpic.AccessToken(epicId), stored.ProtectedTokens);
        Assert.DoesNotContain(FakeEpic.RefreshToken(epicId), stored.ProtectedTokens);
        var session = await fixture.QueryAsync(db => db.SmartSessions.SingleAsync(s => s.State == query["state"].ToString(), Ct));
        Assert.NotNull(session.CompletedAt);
        Assert.DoesNotContain(form["code_verifier"].ToString(), session.ProtectedVerifier);
    }

    [Fact]
    public async Task Standalone_launch_links_the_chosen_Epic_patient_once_Epic_lets_the_token_read_that_chart()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient(tokenNamesPatient: false);
        var reads = fixture.Epic.Calls($"/fhir/Patient/{epicId}");
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={patientId}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}&epicPatient={epicId}", Ct);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"];

        var callback = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={state}", Ct);

        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        Assert.Equal(epicId, (await callback.Content.ReadFromJsonAsync<LinkView>(Json, Ct))!.EpicPatientId);
        Assert.Equal(reads + 1, fixture.Epic.Calls($"/fhir/Patient/{epicId}"));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_005_standalone_launch_refuses_to_link_a_chosen_patient_whose_chart_Epic_will_not_open()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient(tokenNamesPatient: false);
        fixture.Epic.Forbid($"/fhir/Patient/{epicId}");
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={patientId}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}&epicPatient={epicId}", Ct);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"];

        var callback = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={state}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, callback.StatusCode);
        Assert.Equal("Epic did not confirm access", (await callback.ReadProblemAsync()).GetProperty("title").GetString());
        Assert.False(await fixture.QueryAsync(db => db.EpicLinks.AnyAsync(l => l.PatientId == patientId, Ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_EPIC_006_standalone_launch_with_no_chosen_patient_and_none_in_the_token_is_refused_and_logged_without_secrets()
    {
        using var client = fixture.Client();
        var epicId = fixture.Epic.NewPatient(tokenNamesPatient: false);
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={Guid.NewGuid()}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}", Ct);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"];

        var callback = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={state}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, callback.StatusCode);
        Assert.Contains(fixture.ExportedLogs, line => line.Contains("token response names no patient"));
        Assert.DoesNotContain(fixture.ExportedLogs, line => line.Contains(FakeEpic.AccessToken(epicId)) || line.Contains(FakeEpic.Code(epicId)));
    }

    [Fact]
    public async Task Standalone_launch_closes_the_session_when_Epic_is_unavailable_for_the_access_check()
    {
        using var client = fixture.Client();
        var epicId = fixture.Epic.NewPatient(tokenNamesPatient: false);
        fixture.Epic.Server.Given(FakeEpic.Get($"/fhir/Patient/{epicId}")).AtPriority(1).RespondWith(fixture.Epic.Outcome(500));
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={Guid.NewGuid()}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}&epicPatient={epicId}", Ct);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"].ToString();

        var callback = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={state}", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, callback.StatusCode);
        Assert.NotNull((await fixture.QueryAsync(db => db.SmartSessions.SingleAsync(s => s.State == state, Ct))).CompletedAt);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("../Patient")]
    [InlineData("an-id-that-is-far-too-long-to-be-a-fhir-resource-id-because-fhir-caps-it-at-64")]
    public async Task Authorize_refuses_an_Epic_patient_id_that_is_not_a_FHIR_id(string epicPatient)
    {
        using var client = fixture.Client();

        var response = await client.GetAsync($"/v1/smart/authorize?patientId={Guid.NewGuid()}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}&epicPatient={Uri.EscapeDataString(epicPatient)}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.ReadProblemAsync()).GetProperty("errors").TryGetProperty("epicPatient", out _));
    }

    [Fact]
    public async Task A_state_that_was_already_used_or_never_issued_is_refused()
    {
        using var client = fixture.Client();
        var epicId = fixture.Epic.NewPatient();
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={Guid.NewGuid()}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}", Ct);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"];
        await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={state}", Ct);

        var replay = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state={state}", Ct);
        var unknown = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicId)}&state=never-issued", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Single(fixture.Epic.TokenRequestBodies(), b => b.Contains($"code={FakeEpic.Code(epicId)}"));
    }

    [Fact]
    public async Task Epic_denying_the_launch_closes_the_session_without_a_token_exchange()
    {
        using var client = fixture.Client();
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={Guid.NewGuid()}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}", Ct);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"];
        var exchanges = fixture.Epic.TokenRequestBodies().Count();

        var response = await client.GetAsync($"/v1/smart/callback?error=access_denied&state={state}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("access_denied", (await response.ReadProblemAsync()).GetProperty("detail").GetString());
        Assert.Equal(exchanges, fixture.Epic.TokenRequestBodies().Count());
    }

    [Fact]
    public async Task Linking_again_replaces_the_link_for_the_same_patient()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        await client.LinkAsync(fixture, patientId, fixture.Epic.NewPatient());
        var second = fixture.Epic.NewPatient();

        var link = await client.LinkAsync(fixture, patientId, second);

        Assert.Equal(second, link.EpicPatientId);
        Assert.Equal(1, await fixture.QueryAsync(db => db.EpicLinks.CountAsync(l => l.PatientId == patientId, Ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_GOV_003_no_token_code_or_verifier_reaches_the_logs_during_a_launch_and_sync()
    {
        using var client = fixture.Client();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, Guid.NewGuid(), epicId);
        var body = Assert.Single(fixture.Epic.TokenRequestBodies(), b => b.Contains($"code={FakeEpic.Code(epicId)}"));
        var verifier = QueryHelpers.ParseQuery(body)["code_verifier"].ToString();

        var secrets = new[] { FakeEpic.AccessToken(epicId), FakeEpic.RefreshToken(epicId), FakeEpic.Code(epicId), verifier };
        Assert.All(fixture.ExportedLogs, line => Assert.All(secrets, secret => Assert.DoesNotContain(secret, line)));
    }
}
