using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>
/// Checks the JWT an EHR sends with every CDS Hooks call: asymmetric signature from a key in the issuer's allow-listed
/// JWKS, <c>aud</c> equal to the endpoint called, <c>iat</c>, <c>exp</c> at most five minutes later, and a <c>jti</c>
/// never seen before. Returns the issuer, or <c>null</c> for any failure; the reason is never shown to the caller.
/// </summary>
public sealed class CdsJwtValidator(IHttpClientFactory httpFactory, IMemoryCache cache, IOptions<CdsHooksOptions> options, TimeProvider clock)
{
    public const string HttpClientName = "cds-jwks";

    private static readonly string[] Asymmetric =
    [
        SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSha384, SecurityAlgorithms.RsaSha512,
        SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.EcdsaSha384, SecurityAlgorithms.EcdsaSha512,
        SecurityAlgorithms.RsaSsaPssSha256, SecurityAlgorithms.RsaSsaPssSha384, SecurityAlgorithms.RsaSsaPssSha512,
    ];

    private static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan KeySetLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan ForcedRefreshInterval = TimeSpan.FromMinutes(5);
    private static readonly object ReplayLock = new();

    private readonly JsonWebTokenHandler handler = new();

    public async Task<string?> ValidateAsync(string? authorization, string audience, CancellationToken cancellationToken)
    {
        if (authorization is null || !authorization.StartsWith("Bearer ", StringComparison.Ordinal))
        {
            return null;
        }

        JsonWebToken token;
        try
        {
            token = new JsonWebToken(authorization["Bearer ".Length..].Trim());
        }
        catch (Exception e) when (e is ArgumentException or SecurityTokenMalformedException)
        {
            return null;
        }

        var settings = options.Value;
        var client = settings.TrustedClients.FirstOrDefault(c => c.Issuer == token.Issuer);
        if (client is null || (token.TryGetHeaderValue<string>("jku", out var jku) && jku != client.JwksUrl))
        {
            return null;
        }

        var keys = await KeysAsync(client.JwksUrl, token.Kid, cancellationToken);
        var result = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = client.Issuer,
            ValidAudience = audience,
            IssuerSigningKeys = keys,
            ValidAlgorithms = Asymmetric,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = settings.ClockSkew,
        });

        if (!result.IsValid || string.IsNullOrEmpty(token.Id) || token.IssuedAt == DateTime.MinValue
            || token.ValidTo - token.IssuedAt > MaxLifetime)
        {
            return null;
        }

        // shortcut: replay memory is per replica; a token replayed to another replica inside its five minutes is accepted.
        // The call only reads, so the exposure is one extra set of cards. Move to a jti table before a write hook is added.
        var replayKey = $"cds-jti:{client.Issuer}:{token.Id}";
        lock (ReplayLock)
        {
            if (cache.TryGetValue(replayKey, out _))
            {
                return null;
            }

            cache.Set(replayKey, true, new DateTimeOffset(token.ValidTo, TimeSpan.Zero) + settings.ClockSkew);
        }

        return client.Issuer;
    }

    /// <summary>The issuer's keys, cached for an hour. An unknown key id refreshes once per five minutes, no more.</summary>
    private async Task<IList<SecurityKey>> KeysAsync(string jwksUrl, string? kid, CancellationToken cancellationToken)
    {
        var cacheKey = $"cds-jwks:{jwksUrl}";
        if (!cache.TryGetValue(cacheKey, out JsonWebKeySet? set) || set is null)
        {
            set = await FetchAsync(jwksUrl, cacheKey, cancellationToken);
        }

        var refreshKey = $"cds-jwks-refresh:{jwksUrl}";
        if (kid is not null && set?.Keys.All(k => k.Kid != kid) == true && !cache.TryGetValue(refreshKey, out _))
        {
            cache.Set(refreshKey, true, clock.GetUtcNow() + ForcedRefreshInterval);
            set = await FetchAsync(jwksUrl, cacheKey, cancellationToken) ?? set;
        }

        return set?.GetSigningKeys() ?? [];
    }

    private async Task<JsonWebKeySet?> FetchAsync(string jwksUrl, string cacheKey, CancellationToken cancellationToken)
    {
        try
        {
            using var http = httpFactory.CreateClient(HttpClientName);
            var set = new JsonWebKeySet(await http.GetStringAsync(jwksUrl, cancellationToken));
            return cache.Set(cacheKey, set, clock.GetUtcNow() + KeySetLifetime);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or ArgumentException)
        {
            return null;
        }
    }
}
