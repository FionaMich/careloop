using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>
/// SMART Backend Services: CareLoop signs a short JWT with its own private key and swaps it for an access token,
/// with no person signing in. Epic checks the signature against the public JWK Set registered with the app.
/// The token is cached in memory only, never stored or logged.
/// </summary>
public sealed class BackendTokenClient(IHttpClientFactory httpFactory, IOptions<EpicOptions> options, TimeProvider clock)
{
    private static readonly TimeSpan AssertionLifetime = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim gate = new(1, 1);
    private ECDsaSecurityKey? key;
    private (string Token, DateTimeOffset ExpiresAt)? cached;

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn);

    public bool Configured => options.Value.Backend is { ClientId.Length: > 0 };

    public EpicOptions.BackendOptions Settings => Configured ? options.Value.Backend! : throw new InvalidOperationException("Epic:Backend is not configured.");

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (cached is { } hit && clock.GetUtcNow() < hit.ExpiresAt - RenewBefore)
            {
                return hit.Token;
            }

            cached = await RequestAsync(cancellationToken);
            return cached.Value.Token;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Epic answered 401 with the cached token: drop it so the next call asks for a new one.</summary>
    public void Invalidate() => cached = null;

    /// <summary>The client assertion Epic expects: iss = sub = client id, aud = token URL, a unique jti, exp within five minutes.</summary>
    private string CreateAssertion()
    {
        var settings = Settings;
        var now = clock.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.ClientId,
            Audience = settings.TokenUrl,
            Claims = new Dictionary<string, object> { ["sub"] = settings.ClientId, ["jti"] = Guid.NewGuid().ToString("N") },
            IssuedAt = now,
            NotBefore = now,
            Expires = now + AssertionLifetime,
            SigningCredentials = new SigningCredentials(Key(settings), SecurityAlgorithms.EcdsaSha384),
            AdditionalHeaderClaims = new Dictionary<string, object> { ["jku"] = settings.JwksUrl },
        });
    }

    private async Task<(string, DateTimeOffset)> RequestAsync(CancellationToken cancellationToken)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
            ["client_assertion"] = CreateAssertion(),
        });
        HttpResponseMessage response;
        try
        {
            response = await httpFactory.CreateClient("epic").PostAsync(Settings.TokenUrl, form, cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is HttpRequestException or TaskCanceledException)
        {
            throw new EpicUnavailableException(e.GetType().Name, e);
        }

        using (response)
        {
            if ((int)response.StatusCode >= 500)
            {
                throw new EpicUnavailableException($"backend token endpoint HTTP {(int)response.StatusCode}");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SmartException($"backend token endpoint answered HTTP {(int)response.StatusCode}");
            }

            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
            if (token?.AccessToken is null)
            {
                throw new SmartException("backend token response has no access_token");
            }

            return (token.AccessToken, clock.GetUtcNow().AddSeconds(token.ExpiresIn ?? 300));
        }
    }

    private ECDsaSecurityKey Key(EpicOptions.BackendOptions settings)
    {
        if (key is not null)
        {
            return key;
        }

        var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(settings.PrivateKeyPem is { Length: > 0 } pem ? pem : File.ReadAllText(settings.PrivateKeyPath));
        return key = new ECDsaSecurityKey(ecdsa) { KeyId = settings.KeyId };
    }
}
