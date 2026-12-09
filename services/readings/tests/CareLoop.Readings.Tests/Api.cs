using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CareLoop.Readings.Api;

namespace CareLoop.Readings.Tests;

internal static class Api
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static object BloodPressure(Guid patientId, int systolic, int diastolic, DateTimeOffset? at = null, Guid? id = null) =>
        new { id, patientId, kind = "BloodPressure", systolic, diastolic, recordedAt = at ?? DateTimeOffset.UtcNow.AddMinutes(-1), source = "Home" };

    public static object Single(Guid patientId, string kind, decimal value, DateTimeOffset? at = null) =>
        new { patientId, kind, value, recordedAt = at ?? DateTimeOffset.UtcNow.AddMinutes(-1), source = "Device" };

    public static async Task<HttpResponseMessage> PostReadingAsync(this HttpClient client, object reading) =>
        await client.PostAsJsonAsync("/v1/readings", reading, Json, Ct);

    public static async Task<RecordReadingResponse> ReadRecordedAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<RecordReadingResponse>(Json, Ct))!;

    public static async Task<List<AlertView>> AlertsAsync(this HttpClient client, Guid patientId) =>
        (await client.GetFromJsonAsync<List<AlertView>>($"/v1/patients/{patientId}/alerts", Json, Ct))!;
}
