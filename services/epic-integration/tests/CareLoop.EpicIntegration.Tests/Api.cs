using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CareLoop.EpicIntegration.Api;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;

namespace CareLoop.EpicIntegration.Tests;

internal static class Api
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>No auto-redirect: the authorize endpoint answers 302 to Epic and the test reads the Location itself.</summary>
    public static HttpClient Client(this IntegrationFixture fixture) =>
        fixture.App.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>Runs the standalone SMART launch end to end against the fake Epic and returns the resulting link.</summary>
    public static async Task<LinkView> LinkAsync(this HttpClient client, IntegrationFixture fixture, Guid patientId, string epicPatientId)
    {
        var authorize = await client.GetAsync($"/v1/smart/authorize?patientId={patientId}&iss={Uri.EscapeDataString(fixture.Epic.Issuer)}", Ct);
        Assert.Equal(HttpStatusCode.Redirect, authorize.StatusCode);
        var state = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query)["state"].ToString();

        var callback = await client.GetAsync($"/v1/smart/callback?code={FakeEpic.Code(epicPatientId)}&state={state}", Ct);
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        return (await callback.Content.ReadFromJsonAsync<LinkView>(Json, Ct))!;
    }

    public static Task<HttpResponseMessage> SyncAsync(this HttpClient client, Guid patientId) =>
        client.PostAsync($"/v1/patients/{patientId}/epic/sync", null, Ct);

    public static Task<HttpResponseMessage> GetSummaryAsync(this HttpClient client, Guid patientId) =>
        client.GetAsync($"/v1/patients/{patientId}/epic/summary", Ct);

    public static async Task<SummaryView> ReadSummaryAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<SummaryView>(Json, Ct))!;

    public static async Task<JsonElement> ReadProblemAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Json, Ct));
}
