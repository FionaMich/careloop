using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CareLoop.EpicIntegration.Domain;
using Microsoft.Extensions.Caching.Memory;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>
/// SNOMED CT subsumption through a Hermes server (<c>GET /v1/snomed/concepts/{id}/subsumed-by/{ancestor}</c>). Only
/// concept identifiers are sent, never anything about a patient. Any failure answers <c>null</c> so the rules fall back.
/// </summary>
public sealed partial class HermesTerminology(HttpClient http, IMemoryCache cache) : ITerminology
{
    public async Task<bool?> IsAAsync(string conceptId, string ancestorId, CancellationToken cancellationToken)
    {
        // Codes arrive from the EHR's prefetch, so they are checked before they become part of a URL.
        if (!SctId().IsMatch(conceptId) || !SctId().IsMatch(ancestorId))
        {
            return false;
        }

        var key = $"hermes:{conceptId}:{ancestorId}";
        if (cache.TryGetValue(key, out bool known))
        {
            return known;
        }

        try
        {
            using var response = await http.GetAsync($"v1/snomed/concepts/{conceptId}/subsumed-by/{ancestorId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Remember(key, false);
            }

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return body.RootElement.TryGetProperty("subsumedBy", out var answer) && answer.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? Remember(key, answer.GetBoolean())
                : null;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or JsonException or Polly.Timeout.TimeoutRejectedException)
        {
            return null;
        }
    }

    // The hierarchy only changes with a new SNOMED release, so a day is safe.
    private bool Remember(string key, bool answer) => cache.Set(key, answer, TimeSpan.FromHours(24));

    [GeneratedRegex("^[1-9][0-9]{5,17}$")]
    private static partial Regex SctId();
}

/// <summary>Used when no Hermes URL is configured: every descendant check is unknown, so only root codes and ICD-10 match.</summary>
public sealed class NoTerminology : ITerminology
{
    public Task<bool?> IsAAsync(string conceptId, string ancestorId, CancellationToken cancellationToken) => Task.FromResult<bool?>(null);
}
