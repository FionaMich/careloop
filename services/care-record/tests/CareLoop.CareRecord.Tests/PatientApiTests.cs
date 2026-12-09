using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CareLoop.CareRecord.Domain;
using CareLoop.CareRecord.Infrastructure;
using CareLoop.Platform.Logging;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RabbitMQ.Client;

namespace CareLoop.CareRecord.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class PatientApiTests(IntegrationFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string UniqueMrn() => $"SYN-T{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    private static object Registration(string mrn, string given = "Test", string family = "Person", string birthDate = "1960-04-01", DateTimeOffset? deceasedAt = null, string? email = null) =>
        new { mrn, givenName = given, familyName = family, birthDate, sex = "Female", email, deceasedAt };

    private async Task<PatientView> RegisterAsync(HttpClient client, object registration)
    {
        var response = await client.PostAsJsonAsync("/v1/patients", registration, Json, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PatientView>(Json, Ct))!;
    }

    private static object Prescription(string name, string dose = "5 mg", string schedule = "Fixed", params string[] times) =>
        new { name, dose, schedule, timesOfDay = times.Length == 0 ? ["08:00:00"] : times };

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_REC_001_enrolling_a_deceased_patient_is_refused_with_a_409_problem()
    {
        using var client = fixture.App.CreateClient();
        var patient = await RegisterAsync(client, Registration(UniqueMrn(), deceasedAt: DateTimeOffset.UtcNow.AddDays(-2)));

        var response = await client.PostAsJsonAsync($"/v1/patients/{patient.Id}/enrolments", new { programme = "Hypertension", tier = "High" }, Json, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("patient-deceased", problem.GetProperty("code").GetString());
        var after = await client.GetFromJsonAsync<PatientView>($"/v1/patients/{patient.Id}", Json, Ct);
        Assert.Empty(after!.Enrolments);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_REC_002_twins_with_the_same_name_and_birth_date_are_distinct_records_each_found_by_mrn()
    {
        using var client = fixture.App.CreateClient();
        var (firstMrn, secondMrn) = (UniqueMrn(), UniqueMrn());
        var first = await RegisterAsync(client, Registration(firstMrn, "Grace", "Otieno", "2001-09-30"));
        var second = await RegisterAsync(client, Registration(secondMrn, "Grace", "Otieno", "2001-09-30"));

        Assert.NotEqual(first.Id, second.Id);
        foreach (var (mrn, expected) in new[] { (firstMrn, first.Id), (secondMrn, second.Id) })
        {
            var search = await client.PostAsJsonAsync("/v1/patients/_search", new { mrn }, Json, Ct);
            var found = await search.Content.ReadFromJsonAsync<PatientView[]>(Json, Ct);
            Assert.Equal(expected, Assert.Single(found!).Id);
        }
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_REC_003_prescribing_for_a_deceased_patient_is_refused_with_a_409_problem()
    {
        using var client = fixture.App.CreateClient();
        var patient = await RegisterAsync(client, Registration(UniqueMrn(), deceasedAt: DateTimeOffset.UtcNow.AddDays(-1)));

        var response = await client.PostAsJsonAsync($"/v1/patients/{patient.Id}/medicines", Prescription("Amlodipine"), Json, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Refuses_a_second_patient_with_an_mrn_already_registered()
    {
        using var client = fixture.App.CreateClient();
        var mrn = UniqueMrn();
        await RegisterAsync(client, Registration(mrn));

        var response = await client.PostAsJsonAsync("/v1/patients", Registration(mrn.ToLowerInvariant(), "Someone", "Else"), Json, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_a_registration_with_an_invalid_mrn_a_missing_name_or_a_future_birth_date()
    {
        using var client = fixture.App.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/patients", Registration("a b", given: " ", birthDate: "2999-01-01"), Json, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("mrn", out _), "expected an mrn error");
        Assert.True(errors.TryGetProperty("givenName", out _), "expected a givenName error");
        Assert.True(errors.TryGetProperty("birthDate", out _), "expected a birthDate error");
    }

    [Fact]
    public async Task Answers_404_for_a_patient_that_does_not_exist()
    {
        using var client = fixture.App.CreateClient();
        var missing = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/v1/patients/{missing}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/v1/patients/{missing}/enrolments", new { programme = "Diabetes", tier = "Low" }, Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/v1/patients/{missing}/medicines", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_prescribed_warfarin_is_listed_as_high_risk_and_metformin_is_not()
    {
        using var client = fixture.App.CreateClient();
        var patient = await RegisterAsync(client, Registration(UniqueMrn()));

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/v1/patients/{patient.Id}/medicines", Prescription("Warfarin", "5 mg", "Fixed", "18:00:00"), Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/v1/patients/{patient.Id}/medicines", Prescription("Metformin", "500 mg", "Fixed", "08:00:00", "20:00:00"), Json, Ct)).StatusCode);

        var medicines = await client.GetFromJsonAsync<MedicineView[]>($"/v1/patients/{patient.Id}/medicines", Json, Ct);
        Assert.Equal([("Metformin", false), ("Warfarin", true)], medicines!.Select(m => (m.Name, m.HighRisk)).OrderBy(m => m.Name));
    }

    [Fact]
    public async Task Rejects_a_prescription_with_an_unparseable_dose_or_an_as_needed_schedule_with_times()
    {
        using var client = fixture.App.CreateClient();
        var patient = await RegisterAsync(client, Registration(UniqueMrn()));

        var response = await client.PostAsJsonAsync($"/v1/patients/{patient.Id}/medicines", Prescription("Salbutamol", "two puffs", "AsNeeded", "08:00:00"), Json, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("dose", out _), "expected a dose error");
        Assert.True(errors.TryGetProperty("schedule", out _), "expected a schedule error");
    }

    [Fact]
    public async Task Row_level_security_limits_a_patient_scoped_session_to_that_patients_rows()
    {
        using var client = fixture.App.CreateClient();
        var mine = await RegisterAsync(client, Registration(UniqueMrn()));
        var theirs = await RegisterAsync(client, Registration(UniqueMrn()));
        await client.PostAsJsonAsync($"/v1/patients/{mine.Id}/medicines", Prescription("Amlodipine"), Json, Ct);
        await client.PostAsJsonAsync($"/v1/patients/{theirs.Id}/medicines", Prescription("Ramipril"), Json, Ct);

        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.patient_id', @id, true)", connection, transaction))
        {
            scope.Parameters.AddWithValue("id", mine.Id.ToString());
            await scope.ExecuteScalarAsync(Ct);
        }

        await using var visible = new NpgsqlCommand("SELECT (SELECT array_agg(DISTINCT patient_id) FROM medicines), (SELECT array_agg(id) FROM patients)", connection, transaction);
        await using var reader = await visible.ExecuteReaderAsync(Ct);
        await reader.ReadAsync(Ct);
        Assert.Equal([mine.Id], reader.GetFieldValue<Guid[]>(0));
        Assert.Equal([mine.Id], reader.GetFieldValue<Guid[]>(1));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_GOV_002_the_canary_patient_leaves_no_canary_value_in_logs_spans_or_queue_messages()
    {
        var factory = new ConnectionFactory { Uri = new Uri(fixture.RabbitMqUri) };
        await using var connection = await factory.CreateConnectionAsync(Ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        var queue = (await channel.QueueDeclareAsync("", durable: false, exclusive: true, autoDelete: true, cancellationToken: Ct)).QueueName;
        await channel.QueueBindAsync(queue, "careloop.care-record", "", cancellationToken: Ct);
        using var client = fixture.App.CreateClient();

        // A unique MRN that still contains the canary MRN, so the scrubber and the scan both see it.
        var canary = await RegisterAsync(client, Registration($"{Canary.Mrn}-{Random.Shared.Next(10000, 99999)}", Canary.GivenName, Canary.FamilyName, email: Canary.Email));
        await client.PostAsJsonAsync($"/v1/patients/{canary.Id}/enrolments", new { programme = "Hypertension", tier = "Low" }, Json, Ct);
        await client.PostAsJsonAsync($"/v1/patients/{canary.Id}/medicines", Prescription("Warfarin"), Json, Ct);
        await client.PostAsJsonAsync("/v1/patients/_search", new { mrn = canary.Mrn }, Json, Ct);

        var messages = new List<string>();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (messages.Count(m => m.Contains(canary.Id.ToString())) < 3 && DateTime.UtcNow < deadline)
        {
            if (await channel.BasicGetAsync(queue, autoAck: true, Ct) is { } delivery)
            {
                var headers = (delivery.BasicProperties.Headers ?? new Dictionary<string, object?>())
                    .Select(h => $"{h.Key}={(h.Value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : h.Value)}");
                // Wolverine carries the message identity in the AMQP Type property, not in a header.
                messages.Add(Encoding.UTF8.GetString(delivery.Body.Span) + " | type=" + delivery.BasicProperties.Type + " | " + string.Join(" | ", headers));
            }
            else
            {
                await Task.Delay(100, Ct);
            }
        }

        var ours = messages.Where(m => m.Contains(canary.Id.ToString())).ToList();
        Assert.Equal(3, ours.Count);
        Assert.Contains(ours, m => m.Contains("PatientRegistered.v1"));
        Assert.Contains(ours, m => m.Contains("PatientEnrolled.v1"));
        Assert.Contains(ours, m => m.Contains("MedicinePrescribed.v1"));
        var sinks = new Dictionary<string, IEnumerable<string>> { ["queue"] = ours, ["logs"] = fixture.ExportedLogs, ["spans"] = fixture.ExportedSpans };
        foreach (var (sink, lines) in sinks)
        {
            foreach (var value in Canary.Values)
            {
                Assert.False(lines.Any(l => l.Contains(value, StringComparison.OrdinalIgnoreCase)), $"canary value reached the {sink}");
            }
        }
    }

    [Fact]
    public async Task Seeding_twice_creates_each_synthetic_persona_once_with_ruth_on_high_risk_warfarin()
    {
        await using (var scope = fixture.App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Seeder>().SeedAsync(Ct);
        }

        await using (var scope = fixture.App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Seeder>().SeedAsync(Ct);
        }

        using var client = fixture.App.CreateClient();
        foreach (var persona in Seeder.Personas)
        {
            var found = await (await client.PostAsJsonAsync("/v1/patients/_search", new { mrn = persona.Mrn }, Json, Ct)).Content.ReadFromJsonAsync<PatientView[]>(Json, Ct);
            Assert.Single(found!);
        }

        var ruth = Seeder.Personas.Single(p => p.GivenName == "Ruth");
        var ruthId = (await (await client.PostAsJsonAsync("/v1/patients/_search", new { mrn = ruth.Mrn }, Json, Ct)).Content.ReadFromJsonAsync<PatientView[]>(Json, Ct))!.Single().Id;
        var medicines = await client.GetFromJsonAsync<MedicineView[]>($"/v1/patients/{ruthId}/medicines", Json, Ct);
        Assert.Contains(medicines!, m => m.Name == "Warfarin" && m.HighRisk);
    }

    private sealed record PatientView(Guid Id, string Mrn, string GivenName, string FamilyName, IReadOnlyList<EnrolmentView> Enrolments);

    private sealed record EnrolmentView(Programme Programme, Tier Tier);

    private sealed record MedicineView(Guid Id, string Name, string Dose, bool HighRisk);
}
