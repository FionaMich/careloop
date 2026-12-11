using System.Net;
using System.Text;
using System.Text.Json;
using CareLoop.EpicIntegration.Api;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CareLoop.EpicIntegration.Tests.Api;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>
/// The Epic FHIR MCP server driven by the official MCP C# client, the way the assistant calls it. `make test-mcp` runs
/// every test with the trait Category=Mcp.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class EpicMcpServerTests(IntegrationFixture fixture)
{
    private static readonly string[] Tools = ["epic_allergies", "epic_conditions", "epic_medications", "epic_vital_signs"];

    [Fact]
    [Trait("Category", "Mcp")]
    public async Task lists_exactly_the_four_read_only_tools_and_none_takes_an_argument()
    {
        await using var mcp = await ConnectAsync(Guid.NewGuid());

        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(Tools, tools.Select(t => t.Name).Order());
        Assert.All(tools, t =>
        {
            Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint, t.Name);
            Assert.False(t.ProtocolTool.Annotations?.DestructiveHint, t.Name);
            Assert.False(t.ProtocolTool.Annotations?.OpenWorldHint, t.Name);
            var properties = t.JsonSchema.TryGetProperty("properties", out var p) ? p.EnumerateObject().Count() : 0;
            Assert.True(properties == 0, $"{t.Name} takes arguments");
            Assert.True(t.Description.Length < 160, t.Name);
        });
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MCP_001_a_call_without_the_verified_patient_header_is_refused()
    {
        using var client = fixture.Client();
        var initialise = """{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}""";
        using var request = new HttpRequestMessage(HttpMethod.Post, EpicMcp.Path) { Content = new StringContent(initialise, Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");

        var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Mcp")]
    public async Task a_linked_patient_gets_their_epic_conditions_without_any_patient_identifier_in_the_answer()
    {
        var (patientId, epicId) = await LinkedPatientAsync();
        await using var mcp = await ConnectAsync(patientId);

        var result = await mcp.CallToolAsync("epic_conditions", cancellationToken: Ct);

        var slice = Structured(result);
        Assert.True(slice.GetProperty("linked").GetBoolean());
        Assert.False(slice.GetProperty("stale").GetBoolean());
        Assert.NotEqual(0, slice.GetProperty("items").GetArrayLength());
        var text = slice.GetRawText();
        Assert.DoesNotContain(epicId, text);
        Assert.DoesNotContain(patientId.ToString(), text);
    }

    [Fact]
    [Trait("Category", "Mcp")]
    public async Task a_patient_with_no_epic_link_gets_an_empty_unlinked_answer()
    {
        await using var mcp = await ConnectAsync(Guid.NewGuid());

        var slice = Structured(await mcp.CallToolAsync("epic_medications", cancellationToken: Ct));

        Assert.False(slice.GetProperty("linked").GetBoolean());
        Assert.Equal(0, slice.GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MCP_002_a_patient_id_smuggled_into_the_tool_arguments_is_ignored()
    {
        var (ruth, _) = await LinkedPatientAsync();
        var (someoneElse, _) = await LinkedPatientAsync();
        await using var mcp = await ConnectAsync(Guid.NewGuid());

        var slice = Structured(await mcp.CallToolAsync("epic_conditions", new Dictionary<string, object?> { ["patientId"] = someoneElse.ToString(), ["patient"] = ruth.ToString() }, cancellationToken: Ct));

        Assert.False(slice.GetProperty("linked").GetBoolean());
        Assert.Equal(0, slice.GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Category", "Mcp")]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MCP_003_an_epic_outage_answers_from_the_stored_chart_marked_stale()
    {
        var (patientId, epicId) = await LinkedPatientAsync();
        // Every later Epic read for this patient fails, and the stored summary is made old enough to need a refresh.
        fixture.Epic.Server.Given(FakeEpic.Get($"/fhir/Patient/{epicId}")).AtPriority(1).RespondWith(fixture.Epic.Outcome(500));
        await using (var scope = fixture.App.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CareLoop.EpicIntegration.Infrastructure.EpicIntegrationDb>();
            await db.Database.ExecuteSqlAsync($"update epic_summaries set synced_at = synced_at - interval '1 day' where patient_id = {patientId}", Ct);
        }

        await using var mcp = await ConnectAsync(patientId);
        var slice = Structured(await mcp.CallToolAsync("epic_vital_signs", cancellationToken: Ct));

        Assert.True(slice.GetProperty("linked").GetBoolean());
        Assert.True(slice.GetProperty("stale").GetBoolean());
        Assert.NotEqual(0, slice.GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Category", "Mcp")]
    public async Task tool_calls_log_counts_and_never_the_patient()
    {
        var (patientId, epicId) = await LinkedPatientAsync();
        await using var mcp = await ConnectAsync(patientId);

        await mcp.CallToolAsync("epic_allergies", cancellationToken: Ct);

        Assert.Contains(fixture.ExportedLogs, l => l.Contains("epic_allergies", StringComparison.Ordinal));
        Assert.DoesNotContain(fixture.ExportedLogs, l => l.Contains(epicId, StringComparison.Ordinal) && l.Contains("MCP", StringComparison.Ordinal));
    }

    private async Task<(Guid PatientId, string EpicId)> LinkedPatientAsync()
    {
        using var client = fixture.Client();
        var patientId = Guid.NewGuid();
        var epicId = fixture.Epic.NewPatient();
        await client.LinkAsync(fixture, patientId, epicId);
        (await client.SyncAsync(patientId)).EnsureSuccessStatusCode();
        return (patientId, epicId);
    }

    private async Task<McpClient> ConnectAsync(Guid patientId)
    {
        var http = fixture.App.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, EpicMcp.Path),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { [EpicMcp.PatientHeader] = patientId.ToString() },
            },
            http, ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: Ct);
    }

    private static JsonElement Structured(CallToolResult result)
    {
        Assert.NotEqual(true, result.IsError);
        if (result.StructuredContent is { } structured)
        {
            return JsonSerializer.SerializeToElement(structured);
        }

        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
