using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CareLoop.Readings.Api;
using CareLoop.Readings.Domain;
using static CareLoop.Readings.Tests.Api;

namespace CareLoop.Readings.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class AlertTests(IntegrationFixture fixture)
{
    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_READ_003_threshold_only_applies_to_enrolled_programmes()
    {
        using var client = fixture.App.CreateClient();
        var unenrolled = Guid.NewGuid();
        var diabetesOnly = Guid.NewGuid();
        await fixture.EnrolAsync(diabetesOnly, Programme.Diabetes);

        var unenrolledHigh = await client.PostReadingAsync(BloodPressure(unenrolled, 180, 110));
        var otherProgrammeHigh = await client.PostReadingAsync(BloodPressure(diabetesOnly, 180, 110));

        Assert.Equal(HttpStatusCode.Created, unenrolledHigh.StatusCode);
        Assert.Null((await unenrolledHigh.ReadRecordedAsync()).AlertId);
        Assert.Null((await otherProgrammeHigh.ReadRecordedAsync()).AlertId);
        Assert.Empty(await client.AlertsAsync(unenrolled));
        Assert.Empty(await client.AlertsAsync(diabetesOnly));
        Assert.Single((await client.GetFromJsonAsync<List<ReadingView>>($"/v1/patients/{unenrolled}/readings", Json, Ct))!);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_READ_004_repeated_high_readings_do_not_open_new_alerts()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();
        await fixture.EnrolAsync(patientId, Programme.Hypertension, Tier.High);
        var start = DateTimeOffset.UtcNow.AddDays(-3);

        var normal = await (await client.PostReadingAsync(BloodPressure(patientId, 130, 82, start))).ReadRecordedAsync();
        var highs = new List<RecordReadingResponse>();
        foreach (var (s, d, day) in new[] { (148, 94, 1), (152, 96, 2), (146, 92, 3) })
        {
            highs.Add(await (await client.PostReadingAsync(BloodPressure(patientId, s, d, start.AddDays(day).AddMinutes(-5)))).ReadRecordedAsync());
        }

        Assert.Null(normal.AlertId);
        var alertId = Assert.Single(highs.Select(h => h.AlertId).Distinct());
        var alert = Assert.Single(await client.AlertsAsync(patientId));
        Assert.Equal(alertId, alert.Id);
        Assert.Equal(AlertStatus.Raised, alert.Status);
        Assert.Equal(Tier.High, alert.Tier);
        Assert.Equal(highs[0].Reading.Id, alert.ReadingId);
        Assert.Equal(148m, alert.ObservedValue);
        Assert.Equal(highs.Select(h => h.Reading.Id).Order(), alert.ReadingIds.Order());

        var raised = await WaitForAsync(() => fixture.Published.OfType<AlertRaised>().Where(e => e.PatientId == patientId).ToList(), l => l.Count >= 1);
        var published = Assert.Single(raised);
        Assert.Equal((alert.Id, alert.ThresholdId, alert.ReadingId, (Tier?)Tier.High), (published.AlertId, published.ThresholdId, published.ReadingId, published.Tier));
        Assert.Equal(patientId.ToString(), published.PartitionKey);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_READ_004_after_an_alert_is_closed_the_next_breach_opens_a_new_one()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();
        await fixture.EnrolAsync(patientId, Programme.Diabetes);

        var first = (await (await client.PostReadingAsync(Single(patientId, "Glucose", 3.1m, DateTimeOffset.UtcNow.AddHours(-2)))).ReadRecordedAsync()).AlertId;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/v1/alerts/{first}/close", null, Ct)).StatusCode);
        var second = (await (await client.PostReadingAsync(Single(patientId, "Glucose", 13.5m))).ReadRecordedAsync()).AlertId;

        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.Equal([AlertStatus.Raised, AlertStatus.Closed], (await client.AlertsAsync(patientId)).Select(a => a.Status));
        await WaitForAsync(() => fixture.Published.OfType<AlertClosed>().Where(e => e.AlertId == first).ToList(), l => l.Count == 1);
    }

    [Fact]
    public async Task An_alert_moves_raised_to_acknowledged_to_closed_and_refuses_to_be_acknowledged_once_closed()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();
        await fixture.EnrolAsync(patientId, Programme.HeartFailure);
        var alertId = (await (await client.PostReadingAsync(Single(patientId, "HeartRate", 135m))).ReadRecordedAsync()).AlertId;

        var acknowledged = await client.PostAsync($"/v1/alerts/{alertId}/acknowledge", null, Ct);
        var acknowledgedAgain = await client.PostAsync($"/v1/alerts/{alertId}/acknowledge", null, Ct);
        var closed = await client.PostAsync($"/v1/alerts/{alertId}/close", null, Ct);
        var acknowledgeClosed = await client.PostAsync($"/v1/alerts/{alertId}/acknowledge", null, Ct);

        Assert.Equal(AlertStatus.Acknowledged, (await acknowledged.Content.ReadFromJsonAsync<AlertView>(Json, Ct))!.Status);
        Assert.Equal(HttpStatusCode.OK, acknowledgedAgain.StatusCode);
        var final = (await closed.Content.ReadFromJsonAsync<AlertView>(Json, Ct))!;
        Assert.Equal(AlertStatus.Closed, final.Status);
        Assert.NotNull(final.AcknowledgedAt);
        Assert.NotNull(final.ClosedAt);
        Assert.Equal(HttpStatusCode.Conflict, acknowledgeClosed.StatusCode);
        Assert.Equal("alert-closed", (await acknowledgeClosed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/v1/alerts/{Guid.NewGuid()}/close", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Heart_failure_weight_gain_of_more_than_2_kg_in_3_days_raises_an_alert()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();
        await fixture.EnrolAsync(patientId, Programme.HeartFailure);
        var start = DateTimeOffset.UtcNow.AddDays(-6);

        // 72.0 then 73.9 within 3 days is a 1.9 kg rise: no alert. 74.3 two days later is 2.3 above 72.0 but only
        // 0.4 above the lowest weight in its own 3-day window (73.9), so still no alert. 76.0 is 2.1 above 73.9.
        decimal[] weights = [72.0m, 73.9m, 74.3m, 76.0m];
        int[] days = [0, 2, 4, 5];
        var results = new List<Guid?>();
        foreach (var (weight, day) in weights.Zip(days))
        {
            results.Add((await (await client.PostReadingAsync(Single(patientId, "Weight", weight, start.AddDays(day)))).ReadRecordedAsync()).AlertId);
        }

        Assert.Equal([false, false, false, true], results.Select(r => r is not null));
    }

    [Fact]
    public async Task A_clinician_threshold_requiring_two_consecutive_readings_waits_for_the_second()
    {
        using var client = fixture.App.CreateClient();
        // Heart failure has no glucose threshold by default, so this row is this test's alone.
        var put = await client.PutAsJsonAsync("/v1/thresholds/HeartFailure/Glucose", new { rule = "OutsideRange", upper = 15m, consecutiveRequired = 2 }, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var invalid = await client.PutAsJsonAsync("/v1/thresholds/HeartFailure/Glucose", new { rule = "RiseWithinDays", upper = 2m }, Json, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var patientId = Guid.NewGuid();
        await fixture.EnrolAsync(patientId, Programme.HeartFailure);
        var first = await (await client.PostReadingAsync(Single(patientId, "Glucose", 16m, DateTimeOffset.UtcNow.AddHours(-1)))).ReadRecordedAsync();
        var second = await (await client.PostReadingAsync(Single(patientId, "Glucose", 17m))).ReadRecordedAsync();

        Assert.Null(first.AlertId);
        Assert.NotNull(second.AlertId);
        var listed = (await client.GetFromJsonAsync<List<ThresholdView>>("/v1/thresholds", Json, Ct))!;
        Assert.Contains(listed, t => t is { Programme: Programme.HeartFailure, Metric: Metric.Glucose, ConsecutiveRequired: 2 });
        Assert.Contains(listed, t => t is { Programme: Programme.Hypertension, Metric: Metric.Systolic, Upper: 140m });
    }

    private static async Task<T> WaitForAsync<T>(Func<T> read, Func<T, bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var value = read();
            if (done(value) || DateTime.UtcNow > deadline)
            {
                return value;
            }

            await Task.Delay(100, Ct);
        }
    }
}
