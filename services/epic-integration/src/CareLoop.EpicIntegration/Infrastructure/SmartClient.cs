using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CareLoop.EpicIntegration.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>The SMART discovery document, the part CareLoop uses.</summary>
public sealed record SmartConfiguration(
    [property: JsonPropertyName("authorization_endpoint")] string AuthorizationEndpoint,
    [property: JsonPropertyName("token_endpoint")] string TokenEndpoint,
    [property: JsonPropertyName("code_challenge_methods_supported")] string[]? CodeChallengeMethodsSupported);

/// <summary>The authorization server refused the exchange (4xx). Its body is not echoed to the caller.</summary>
public sealed class SmartException(string reason) : Exception($"SMART authorization failed: {reason}");

/// <summary>SMART App Launch: discovery (cached per issuer) and the token endpoint, as a public client with PKCE.</summary>
public sealed class SmartClient(HttpClient http, IMemoryCache cache, IOptions<EpicOptions> options, TimeProvider clock)
{
    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("scope")] string? Scope,
        [property: JsonPropertyName("patient")] string? Patient,
        [property: JsonPropertyName("fhirUser")] string? FhirUser);

    public async Task<SmartConfiguration> DiscoverAsync(Uri issuer, CancellationToken cancellationToken)
    {
        var wellKnown = new Uri(issuer.AbsoluteUri.TrimEnd('/') + "/.well-known/smart-configuration");
        return await cache.GetOrCreateAsync(wellKnown, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            return await FetchAsync(wellKnown, cancellationToken);
        }) ?? throw new SmartException("discovery returned nothing");
    }

    public Task<TokenSet> ExchangeCodeAsync(string tokenEndpoint, string code, string codeVerifier, string redirectUri, string? knownPatientId, CancellationToken cancellationToken) =>
        PostAsync(tokenEndpoint, new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = options.Value.ClientId,
            ["code_verifier"] = codeVerifier,
        }, knownPatientId, cancellationToken);

    public Task<TokenSet> RefreshAsync(string tokenEndpoint, string refreshToken, string knownPatientId, CancellationToken cancellationToken) =>
        PostAsync(tokenEndpoint, new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = options.Value.ClientId,
        }, knownPatientId, cancellationToken);

    private async Task<SmartConfiguration> FetchAsync(Uri wellKnown, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, wellKnown), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new SmartException($"discovery answered HTTP {(int)response.StatusCode}");
        }

        var configuration = await response.Content.ReadFromJsonAsync<SmartConfiguration>(cancellationToken);
        if (configuration is null || string.IsNullOrEmpty(configuration.AuthorizationEndpoint) || string.IsNullOrEmpty(configuration.TokenEndpoint))
        {
            throw new SmartException("discovery document lacks the authorization or token endpoint");
        }

        return configuration;
    }

    /// <summary>A refresh response may omit <c>patient</c>; the id the link already knows is kept in that case.</summary>
    private async Task<TokenSet> PostAsync(string tokenEndpoint, Dictionary<string, string> form, string? knownPatientId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Post, tokenEndpoint) { Content = new FormUrlEncodedContent(form) }, cancellationToken);
        if ((int)response.StatusCode >= 500)
        {
            throw new EpicUnavailableException($"token endpoint HTTP {(int)response.StatusCode}");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new SmartException($"token endpoint answered HTTP {(int)response.StatusCode}");
        }

        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        if (token?.AccessToken is null)
        {
            throw new SmartException("token response has no access_token");
        }

        var patient = token.Patient ?? knownPatientId ?? throw new SmartException("token response names no patient");
        return new TokenSet(token.AccessToken, token.RefreshToken, clock.GetUtcNow().AddSeconds(token.ExpiresIn ?? 3600), token.Scope, patient, token.FhirUser);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            try
            {
                return await http.SendAsync(request, cancellationToken);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is HttpRequestException or TaskCanceledException)
            {
                throw new EpicUnavailableException(e.GetType().Name, e);
            }
        }
    }
}
