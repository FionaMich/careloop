using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>Epic answered 401: the access token is expired or revoked. The caller refreshes once, then gives up.</summary>
public sealed class EpicUnauthorizedException() : Exception("Epic rejected the access token.");

/// <summary>Epic could not be reached or answered 5xx or 429 after the retries; the circuit may be open.</summary>
public sealed class EpicUnavailableException(string reason, Exception? inner = null) : Exception($"Epic is unavailable: {reason}", inner);

/// <summary>Epic answered, but not with the resource asked for (404, 403, malformed body).</summary>
public sealed class EpicReadException(string reason) : Exception($"Epic read failed: {reason}");

/// <summary>
/// Typed FHIR R4 reads over the "epic" HttpClient (10 s attempt timeout, 3 retries with jitter on 5xx, 429 and
/// transport errors honouring Retry-After, circuit breaker; see Program.cs). Parses with the Firely SDK in
/// ostrich mode: Epic extensions and unknown elements are skipped rather than failing the read.
/// </summary>
public sealed class EpicFhirClient(HttpClient http)
{
    internal static readonly JsonSerializerOptions FhirJson = new JsonSerializerOptions().ForFhir(ModelInfo.ModelInspector).UsingMode(DeserializationMode.Ostrich);

    public async Task<T> ReadAsync<T>(Uri baseUrl, string accessToken, string relativePath, CancellationToken cancellationToken)
        where T : Resource
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUrl, relativePath));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/fhir+json"));

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is HttpRequestException or TimeoutRejectedException or BrokenCircuitException or TaskCanceledException)
        {
            throw new EpicUnavailableException(e.GetType().Name, e);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new EpicUnauthorizedException();
            }

            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new EpicUnavailableException($"HTTP {(int)response.StatusCode}");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new EpicReadException($"HTTP {(int)response.StatusCode} for {typeof(T).Name}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            try
            {
                return JsonSerializer.Deserialize<T>(json, FhirJson) ?? throw new EpicReadException($"empty {typeof(T).Name}");
            }
            catch (JsonException e)
            {
                throw new EpicReadException($"unparseable {typeof(T).Name}: {e.GetType().Name}");
            }
        }
    }
}
