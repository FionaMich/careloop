using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CareLoop.Assistant.Domain;
using CareLoop.Platform.Logging;

namespace CareLoop.Assistant.Infrastructure;

public interface IPatientContextSource
{
    Task<PatientContext> LoadAsync(Guid patientId, CancellationToken cancellationToken);
}

/// <summary>
/// Reads the patient's own records through the gateway with the service's typed HttpClient (5 s timeout).
/// An upstream that is down leaves its part empty, so the assistant answers from less rather than failing;
/// only ids are logged.
/// </summary>
public sealed class UpstreamPatientContextSource(HttpClient http, TimeProvider clock, ILogger<UpstreamPatientContextSource> logger) : IPatientContextSource
{
    public const int ReadingDays = 14;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task<PatientContext> LoadAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow().AddDays(-ReadingDays);
        var patient = await GetAsync<PatientDto>($"/care-record/v1/patients/{patientId}", patientId, cancellationToken);
        var medicines = await GetAsync<MedicineDto[]>($"/care-record/v1/patients/{patientId}/medicines", patientId, cancellationToken) ?? [];
        var readings = await GetAsync<ReadingDto[]>($"/readings/v1/patients/{patientId}/readings?from={Uri.EscapeDataString(since.ToString("O"))}", patientId, cancellationToken) ?? [];
        var alerts = await GetAsync<AlertDto[]>($"/readings/v1/patients/{patientId}/alerts", patientId, cancellationToken) ?? [];
        var cases = await GetAsync<CaseDto[]>("/care-coordination/v1/worklist", patientId, cancellationToken) ?? [];

        return new PatientContext(
            patient is null ? [] : [$"{patient.GivenName} {patient.FamilyName}", patient.FamilyName, patient.Email ?? "", patient.Mrn],
            patient?.Enrolments.Select(e => e.Programme).ToList() ?? [],
            medicines.Select(m => new Medicine(m.Name, m.Dose, m.Schedule == "Fixed" ? $"at {string.Join(", ", m.TimesOfDay)}" : m.Schedule, m.HighRisk)).ToList(),
            readings.Select(r => new Reading(r.Kind, r.Kind == "BloodPressure" ? $"{r.Systolic}/{r.Diastolic} {r.Unit}" : $"{r.Value} {r.Unit}", DateOnly.FromDateTime(r.RecordedAt.Date))).ToList(),
            alerts.Where(a => a.Status != "Closed").Select(a => new Alert(a.Kind, a.Status, DateOnly.FromDateTime(a.RaisedAt.Date))).ToList(),
            cases.Where(c => c.PatientId == patientId).Select(c => new OpenCase(c.State, c.Priority, DateOnly.FromDateTime(c.OpenedAt.Date))).ToList());
    }

    private async Task<T?> GetAsync<T>(string path, Guid patientId, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var response = await http.GetAsync(path, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                using (logger.BeginPatientScope(patientId))
                {
                    logger.LogWarning("Upstream {Path} answered {Status}; answering without it", path.Split('?')[0].Replace(patientId.ToString(), "{id}"), (int)response.StatusCode);
                }

                return null;
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            using (logger.BeginPatientScope(patientId))
            {
                logger.LogWarning("Upstream {Path} unreachable ({Error}); answering without it", path.Split('?')[0].Replace(patientId.ToString(), "{id}"), e.GetType().Name);
            }

            return null;
        }
    }

    private sealed record EnrolmentDto(string Programme, string Tier);

    private sealed record PatientDto(Guid Id, string Mrn, string GivenName, string FamilyName, string? Email, EnrolmentDto[] Enrolments);

    private sealed record MedicineDto(Guid Id, string Name, string Dose, string Schedule, string[] TimesOfDay, bool HighRisk);

    private sealed record ReadingDto(string Kind, int? Systolic, int? Diastolic, decimal? Value, string Unit, DateTimeOffset RecordedAt);

    private sealed record AlertDto(string Kind, string Status, DateTimeOffset RaisedAt);

    private sealed record CaseDto(Guid PatientId, string State, string Priority, DateTimeOffset OpenedAt);
}
