using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CareLoop.CareRecord.Domain;
using Microsoft.Extensions.Options;

namespace CareLoop.CareRecord.Infrastructure;

public sealed class EhrbaseOptions
{
    /// <summary>For example http://ehrbase:8080/ehrbase/rest/openehr/v1/. Empty switches the review endpoints off (503).</summary>
    public string? BaseUrl { get; set; }
    public string? User { get; set; }
    public string? Password { get; set; }
    public string Territory { get; set; } = "US";
}

public sealed record StoredBloodPressure(string CompositionUid, DateTimeOffset MeasuredAt, decimal Systolic, decimal Diastolic);

public sealed class EhrbaseUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The openEHR REST API of EHRbase. Each CareLoop patient has one EHR whose subject is the patient's
/// CareLoop id in the "careloop" namespace, so no name or MRN ever reaches EHRbase.
/// </summary>
public sealed class EhrbaseClient(HttpClient http, IOptions<EhrbaseOptions> options)
{
    public const string SubjectNamespace = "careloop";
    private static readonly MediaTypeHeaderValue Json = new("application/json");

    public static void Configure(HttpClient http, EhrbaseOptions options)
    {
        http.BaseAddress = new Uri(options.BaseUrl!.TrimEnd('/') + "/");
        if (options.User is { Length: > 0 } user)
        {
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{options.Password}"));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }
    }

    /// <summary>Uploads the operational template. A template that is already there (409) counts as done.</summary>
    public async Task UploadTemplateAsync(Stream opt, CancellationToken ct)
    {
        using var content = new StreamContent(opt);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "definition/template/adl1.4") { Content = content }, ct);
        if (response.StatusCode is not HttpStatusCode.Conflict)
        {
            Ensure(response, "upload the template");
        }
    }

    /// <summary>Finds the patient's EHR, creating it on first use. Two racing creates settle on the one EHRbase keeps.</summary>
    public async Task<string> GetOrCreateEhrAsync(Guid patientId, CancellationToken ct)
    {
        if (await FindEhrAsync(patientId, ct) is { } existing)
        {
            return existing;
        }

        var status = new
        {
            _type = "EHR_STATUS",
            archetype_node_id = "openEHR-EHR-EHR_STATUS.generic.v1",
            name = new { value = "EHR status" },
            subject = new
            {
                external_ref = new
                {
                    id = new { _type = "GENERIC_ID", value = patientId.ToString(), scheme = "careloop_patient_id" },
                    @namespace = SubjectNamespace,
                    type = "PERSON",
                },
            },
            is_modifiable = true,
            is_queryable = true,
        };
        var request = new HttpRequestMessage(HttpMethod.Post, "ehr") { Content = JsonContent.Create(status) };
        request.Headers.Add("Prefer", "return=representation");
        using var response = await SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.Conflict && await FindEhrAsync(patientId, ct) is { } raced)
        {
            return raced;
        }

        Ensure(response, "create an EHR");
        return ReadEhrId(await response.Content.ReadFromJsonAsync<JsonElement>(ct));
    }

    /// <summary>Commits one composition in FLAT form and returns its versioned uid.</summary>
    public async Task<string> CommitAsync(string ehrId, IReadOnlyDictionary<string, object> flat, CancellationToken ct)
    {
        var url = $"ehr/{Uri.EscapeDataString(ehrId)}/composition?templateId={Uri.EscapeDataString(BloodPressureReview.TemplateId)}&format=FLAT";
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(flat, Json) };
        request.Headers.Add("Prefer", "return=minimal");
        using var response = await SendAsync(request, ct);
        Ensure(response, "store the review");
        return response.Headers.ETag?.Tag.Trim('"')
            ?? response.Headers.Location?.Segments[^1]
            ?? throw new EhrbaseUnavailableException("EHRbase stored the review but returned no id.");
    }

    public async Task<IReadOnlyList<StoredBloodPressure>> LatestBloodPressuresAsync(string ehrId, CancellationToken ct)
    {
        var body = new { q = BloodPressureReview.LatestQuery, query_parameters = new Dictionary<string, string> { ["ehr_id"] = ehrId } };
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "query/aql") { Content = JsonContent.Create(body) }, ct);
        Ensure(response, "query the reviews");
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!result.TryGetProperty("rows", out var rows))
        {
            return [];
        }

        return rows.EnumerateArray()
            .Where(r => r.GetArrayLength() == 4 && r[2].ValueKind == JsonValueKind.Number && r[3].ValueKind == JsonValueKind.Number)
            .Select(r => new StoredBloodPressure(r[0].GetString() ?? "", DateTimeOffset.Parse(r[1].GetString()!, System.Globalization.CultureInfo.InvariantCulture), r[2].GetDecimal(), r[3].GetDecimal()))
            .ToArray();
    }

    /// <summary>Returns the EHR id for a patient, or null when the patient has no EHR yet.</summary>
    public async Task<string?> FindEhrAsync(Guid patientId, CancellationToken ct)
    {
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"ehr?subject_id={patientId}&subject_namespace={SubjectNamespace}"), ct);
        if (response.StatusCode is HttpStatusCode.NotFound)
        {
            return null;
        }

        Ensure(response, "find the EHR");
        return ReadEhrId(await response.Content.ReadFromJsonAsync<JsonElement>(ct));
    }

    private static string ReadEhrId(JsonElement ehr) =>
        ehr.TryGetProperty("ehr_id", out var id) && id.TryGetProperty("value", out var value) && value.GetString() is { Length: > 0 } text
            ? text
            : throw new EhrbaseUnavailableException("EHRbase returned an EHR without an id.");

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.BaseUrl))
        {
            throw new EhrbaseUnavailableException("EHRbase is not configured.");
        }

        try
        {
            using (request)
            {
                return await http.SendAsync(request, ct);
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new EhrbaseUnavailableException("EHRbase did not answer.", e);
        }
    }

    // The response body is not logged or rethrown: EHRbase echoes submitted values in its errors.
    private static void Ensure(HttpResponseMessage response, string action)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new EhrbaseUnavailableException($"EHRbase could not {action} (HTTP {(int)response.StatusCode}).");
        }
    }
}
