using System.Net;
using System.Text;
using System.Text.Json;
using CareLoop.EpicIntegration.Api;
using Microsoft.IdentityModel.JsonWebTokens;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using static CareLoop.EpicIntegration.Tests.Api;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>The CareLoop Connector driven by the official MCP C# client, standing in for Epic's Agent Factory.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class CareLoopConnectorTests(IntegrationFixture fixture)
{
    private static readonly string[] Tools = ["careloop_between_visit_summary", "careloop_care_gaps", "careloop_latest_readings", "careloop_open_referrals"];

    [Fact]
    [Trait("Category", "Mcp")]
    public async Task lists_exactly_the_four_read_only_connector_tools_and_none_of_the_internal_epic_tools()
    {
        await using var mcp = await ConnectAsync("eSynNobody");

        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal("careloop-connector", mcp.ServerInfo?.Name);
        Assert.Equal(Tools, tools.Select(t => t.Name).Order());
        Assert.All(tools, t =>
        {
            Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint, t.Name);
            Assert.False(t.ProtocolTool.Annotations?.DestructiveHint, t.Name);
            var properties = t.JsonSchema.TryGetProperty("properties", out var p) ? p.EnumerateObject().Count() : 0;
            Assert.True(properties == 0, $"{t.Name} takes arguments");
            Assert.True(t.Description.Length < 160, t.Name);
        });
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CON_001_a_call_without_the_open_chart_is_refused()
    {
        var response = await PostListAsync(headers: []);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CON_002_a_token_for_one_chart_cannot_read_another()
    {
        var token = new JsonWebTokenHandler().CreateToken(
            """{"iss":"https://epic.synthetic.test","patient":"eSynOther"}""");

        var response = await PostListAsync(headers: [(CareLoopConnector.EpicPatientHeader, "eSynRequested"), ("Authorization", $"Bearer {token}")]);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Mcp")]
    public async Task a_linked_patient_gets_gaps_readings_referrals_and_a_summary_with_no_identifier_in_any_answer()
    {
        var (patientId, epicId) = await LinkedPatientAsync();
        var caseId = Guid.NewGuid();
        Upstream($"/readings/v1/patients/{patientId}/readings",
            $$"""
            [{"id":"{{Guid.NewGuid()}}","patientId":"{{patientId}}","kind":"BloodPressure","systolic":152,"diastolic":94,"unit":"mmHg","recordedAt":"2026-12-10T08:00:00Z"},
                 {"id":"{{Guid.NewGuid()}}","patientId":"{{patientId}}","kind":"BloodPressure","systolic":138,"diastolic":88,"unit":"mmHg","recordedAt":"2026-12-11T08:00:00Z"},
                 {"id":"{{Guid.NewGuid()}}","patientId":"{{patientId}}","kind":"Weight","value":81.4,"unit":"kg","recordedAt":"2026-12-09T08:00:00Z"}]
            """);
        Upstream($"/readings/v1/patients/{patientId}/alerts", $$"""[{"patientId":"{{patientId}}","kind":"BloodPressure","status":"Open"}]""");
        Upstream("/care-coordination/v1/worklist",
            $$"""
            [{"id":"{{caseId}}","patientId":"{{patientId}}","priority":"High","reasons":[
                 {"kind":"AlertRaised","code":"bp-high","observedAt":"2026-12-10T08:00:00Z","acknowledged":false},
                 {"kind":"ReferralOverdue","code":"cardiology","observedAt":"2026-12-01T00:00:00Z","acknowledged":true}]}]
            """,
            ("patientId", patientId.ToString()));
        await using var mcp = await ConnectAsync(epicId);

        var gaps = await CallAsync(mcp, "careloop_care_gaps");
        var readings = await CallAsync(mcp, "careloop_latest_readings");
        var referrals = await CallAsync(mcp, "careloop_open_referrals");
        var summary = await CallAsync(mcp, "careloop_between_visit_summary");

        // The synthetic patient has hypertension and diabetes, with no blood pressure or HbA1c on record.
        Assert.Equal(["htn-bp", "dm-hba1c"], gaps.GetProperty("items").EnumerateArray().Select(g => g.GetProperty("rule").GetString()));
        var latest = readings.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["BloodPressure", "Weight"], latest.Select(r => r.GetProperty("kind").GetString()));
        Assert.Equal(138, latest[0].GetProperty("systolic").GetInt32());
        var referral = Assert.Single(referrals.GetProperty("items").EnumerateArray());
        Assert.Equal("cardiology", referral.GetProperty("code").GetString());
        var counts = summary.GetProperty("summary");
        Assert.True(summary.GetProperty("complete").GetBoolean());
        Assert.Equal(1, counts.GetProperty("openAlerts").GetInt32());
        Assert.Equal(1, counts.GetProperty("openReferrals").GetInt32());
        Assert.Equal(2, counts.GetProperty("careGaps").GetInt32());
        Assert.Equal(152, counts.GetProperty("readings")[0].GetProperty("highest").GetDecimal());
        foreach (var answer in new[] { gaps, readings, referrals, summary })
        {
            var text = answer.GetRawText();
            Assert.DoesNotContain(patientId.ToString(), text);
            Assert.DoesNotContain(epicId, text);
        }
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CON_003_two_careloop_patients_linked_to_one_epic_record_get_no_answer_rather_than_a_guess()
    {
        var (_, epicId) = await LinkedPatientAsync();
        using (var client = fixture.Client())
        {
            await client.LinkAsync(fixture, Guid.NewGuid(), epicId);
        }

        await using var mcp = await ConnectAsync(epicId);
        var readings = await CallAsync(mcp, "careloop_latest_readings");

        Assert.False(readings.GetProperty("linked").GetBoolean());
        Assert.Equal(0, readings.GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CON_004_a_source_that_is_down_marks_the_answer_incomplete_instead_of_failing()
    {
        var (patientId, epicId) = await LinkedPatientAsync();
        fixture.Epic.Server.Given(Request.Create().WithPath($"/readings/v1/patients/{patientId}/readings").UsingGet())
            .AtPriority(1).RespondWith(Response.Create().WithStatusCode(503));
        await using var mcp = await ConnectAsync(epicId);

        var readings = await CallAsync(mcp, "careloop_latest_readings");
        var summary = await CallAsync(mcp, "careloop_between_visit_summary");

        Assert.True(readings.GetProperty("linked").GetBoolean());
        Assert.False(readings.GetProperty("complete").GetBoolean());
        Assert.False(summary.GetProperty("complete").GetBoolean());
        Assert.Contains(fixture.ExportedLogs, l => l.Contains("Connector source", StringComparison.Ordinal) && !l.Contains(patientId.ToString(), StringComparison.Ordinal));
    }

    private async Task<(Guid PatientId, string EpicId)> LinkedPatientAsync()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);
        // The care-gap read asks for the rules' LOINC codes: none recorded, so both programmes show a gap.
        fixture.Epic.Read("/fhir/Observation", fixture.Epic.Fixture("synthetic-empty-bundle.json", epicId), ("patient", epicId), ("code", "*"));
        return (patientId, epicId);
    }

    private void Upstream(string path, string body, params (string Name, string Value)[] query) =>
        fixture.Epic.Server.Given(FakeEpic.Get(path, query)).AtPriority(5)
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBody(body));

    private async Task<HttpResponseMessage> PostListAsync((string Name, string Value)[] headers)
    {
        using var client = fixture.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, CareLoopConnector.Path)
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await client.SendAsync(request, Ct);
    }

    private async Task<McpClient> ConnectAsync(string epicPatientId)
    {
        var http = fixture.App.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, CareLoopConnector.Path),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { [CareLoopConnector.EpicPatientHeader] = epicPatientId },
            },
            http, ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: Ct);
    }

    private static async Task<JsonElement> CallAsync(McpClient mcp, string tool)
    {
        var result = await mcp.CallToolAsync(tool, cancellationToken: Ct);
        Assert.NotEqual(true, result.IsError);
        return result.StructuredContent is { } structured
            ? JsonSerializer.SerializeToElement(structured)
            : JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text).RootElement.Clone();
    }
}
