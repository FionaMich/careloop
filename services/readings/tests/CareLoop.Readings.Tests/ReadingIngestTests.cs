using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CareLoop.Platform.Logging;
using CareLoop.Readings.Api;
using CareLoop.Readings.Domain;
using CareLoop.Readings.Infrastructure;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using static CareLoop.Readings.Tests.Api;

namespace CareLoop.Readings.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class ReadingIngestTests(IntegrationFixture fixture)
{
    [Theory]
    [Trait("Category", "EdgeCase")]
    [InlineData("BloodPressure", 300, 80, null, "systolic-plausible-range")]
    [InlineData("BloodPressure", 120, 10, null, "diastolic-plausible-range")]
    [InlineData("Glucose", null, null, 55.0, "glucose-plausible-range")]
    [InlineData("Weight", null, null, 4.0, "weight-plausible-range")]
    [InlineData("HeartRate", null, null, 400.0, "heartrate-plausible-range")]
    public async Task EC_READ_001_impossible_reading_is_rejected(string kind, int? systolic, int? diastolic, double? value, string rule)
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();

        var response = await client.PostReadingAsync(new { patientId, kind, systolic, diastolic, value = (decimal?)value, recordedAt = DateTimeOffset.UtcNow, source = "Home" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(rule, problem.GetProperty("rule").GetString());
        Assert.Empty((await client.GetFromJsonAsync<List<ReadingView>>($"/v1/patients/{patientId}/readings", Json, Ct))!);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_READ_002_future_or_dst_gap_timestamps_handled()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();

        var future = await client.PostReadingAsync(BloodPressure(patientId, 120, 80, DateTimeOffset.UtcNow.AddMinutes(10)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, future.StatusCode);
        Assert.Equal("recorded-at-in-future", (await future.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("rule").GetString());

        // 02:30 on 8 March 2026 does not exist on a New York wall clock (02:00 jumps to 03:00). A phone that has not
        // yet switched to -04:00 still sends one exact instant, 07:30 UTC, and that is what is stored.
        var inGap = DateTimeOffset.Parse("2026-03-08T02:30:00-05:00");
        var gap = await client.PostReadingAsync(BloodPressure(patientId, 120, 80, inGap));
        Assert.Equal(HttpStatusCode.Created, gap.StatusCode);
        var stored = (await gap.ReadRecordedAsync()).Reading;
        Assert.Equal(inGap, stored.RecordedAt);
        Assert.Equal(TimeSpan.FromHours(-5), stored.RecordedAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero), stored.RecordedAt.ToUniversalTime());

        // The hour repeated on 1 November 2026: the same wall-clock time twice, kept apart by its offset.
        var firstPass = DateTimeOffset.Parse("2026-11-01T01:30:00-04:00");
        var secondPass = DateTimeOffset.Parse("2026-11-01T01:30:00-05:00");
        Assert.Equal(HttpStatusCode.Created, (await client.PostReadingAsync(BloodPressure(patientId, 121, 81, firstPass))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostReadingAsync(BloodPressure(patientId, 122, 82, secondPass))).StatusCode);
        var listed = (await client.GetFromJsonAsync<List<ReadingView>>($"/v1/patients/{patientId}/readings?kind=BloodPressure", Json, Ct))!;
        Assert.Equal([inGap, firstPass, secondPass], listed.Select(r => r.RecordedAt));
        Assert.Equal([TimeSpan.FromHours(-5), TimeSpan.FromHours(-4), TimeSpan.FromHours(-5)], listed.Select(r => r.RecordedAt.Offset));
    }

    private static readonly Gen<(ReadingKind Kind, int Systolic, int Diastolic, decimal Value)> AnyReading =
        from kind in Gen.Elements(Enum.GetValues<ReadingKind>())
        from systolic in Gen.Choose(0, 320)
        from diastolic in Gen.Choose(0, 200)
        from tenths in Gen.Choose(0, 4000)
        select (kind, systolic, diastolic, tenths / 10m);

    [Property(MaxTest = 60)]
    public Property Every_reading_outside_its_bounds_is_refused_and_every_reading_inside_is_stored() =>
        Prop.ForAll(AnyReading.ToArbitrary(), r =>
        {
            using var client = fixture.App.CreateClient();
            var patientId = Guid.NewGuid();
            var observations = r.Kind == ReadingKind.BloodPressure
                ? Measurement.BloodPressure(r.Systolic, r.Diastolic).Observations
                : Measurement.Single(r.Kind, r.Value).Observations;
            var plausible = observations.All(o => PlausibilityRules.ByMetric[o.Metric].IsPlausible(o.Value));
            object body = r.Kind == ReadingKind.BloodPressure
                ? BloodPressure(patientId, r.Systolic, r.Diastolic)
                : Single(patientId, r.Kind.ToString(), r.Value);

            var status = client.PostReadingAsync(body).GetAwaiter().GetResult().StatusCode;
            var stored = client.GetFromJsonAsync<List<ReadingView>>($"/v1/patients/{patientId}/readings", Json, Ct).GetAwaiter().GetResult()!;

            return plausible
                ? status == HttpStatusCode.Created && stored.Count == 1
                : status == HttpStatusCode.UnprocessableEntity && stored.Count == 0;
        });

    [Theory]
    [InlineData("""{"kind":"BloodPressure","systolic":120,"diastolic":80,"recordedAt":"2026-12-01T08:00:00Z","source":"Home"}""", "patientId")]
    [InlineData("""{"patientId":"6d8f8f3e-1111-4c3a-9a51-6a3c6d1b2f01","kind":"Glucose","systolic":120,"recordedAt":"2026-12-01T08:00:00Z","source":"Home"}""", "value")]
    [InlineData("""{"patientId":"6d8f8f3e-1111-4c3a-9a51-6a3c6d1b2f01","systolic":120,"diastolic":80,"recordedAt":"2026-12-01T08:00:00Z","source":"Home"}""", "kind")]
    public async Task A_reading_missing_a_field_its_kind_needs_is_refused_naming_the_field(string body, string field)
    {
        using var client = fixture.App.CreateClient();

        var response = await client.PostAsync("/v1/readings", new StringContent(body, Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task A_glucose_reading_in_mg_per_dl_is_refused_rather_than_misread()
    {
        using var client = fixture.App.CreateClient();

        var response = await client.PostReadingAsync(new { patientId = Guid.NewGuid(), kind = "Glucose", value = 5.5m, unit = "mg/dL", recordedAt = DateTimeOffset.UtcNow, source = "Home" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("unit", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("rule").GetString());
    }

    [Fact]
    public async Task Resending_a_reading_with_the_same_id_stores_it_once()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();
        var reading = BloodPressure(patientId, 124, 79, id: Guid.NewGuid());

        var first = await client.PostReadingAsync(reading);
        var second = await client.PostReadingAsync(reading);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal((await first.ReadRecordedAsync()).Reading.Id, (await second.ReadRecordedAsync()).Reading.Id);
        Assert.Single((await client.GetFromJsonAsync<List<ReadingView>>($"/v1/patients/{patientId}/readings", Json, Ct))!);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_GOV_001_posting_readings_for_the_canary_patient_never_puts_canary_values_in_the_logs()
    {
        using var client = fixture.App.CreateClient();
        var canary = Seeder.PatientIds["canary"];
        var logsBefore = fixture.ExportedLogs.Count;

        // A client that slips patient details into unknown fields or a malformed enum must not get them logged.
        var withExtras = new { patientId = canary, kind = "BloodPressure", systolic = 124, diastolic = 80, recordedAt = DateTimeOffset.UtcNow, source = "Home", note = $"{Canary.GivenName} {Canary.FamilyName}", email = Canary.Email };
        var malformed = $$"""{"patientId":"{{canary}}","kind":"{{Canary.Mrn}}","systolic":124,"diastolic":80,"recordedAt":"2026-12-01T08:00:00Z","source":"Home"}""";

        Assert.Equal(HttpStatusCode.Created, (await client.PostReadingAsync(withExtras)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostReadingAsync(BloodPressure(canary, 400, 80))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/v1/readings", new StringContent(malformed, Encoding.UTF8, "application/json"), Ct)).StatusCode);

        var lines = fixture.ExportedLogs.Skip(logsBefore).ToList();
        Assert.Contains(lines, l => l.Contains("/v1/readings"));
        Assert.All(lines, line => Assert.All(Canary.Values, value => Assert.DoesNotContain(value, line, StringComparison.OrdinalIgnoreCase)));
    }
}
