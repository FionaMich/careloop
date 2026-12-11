using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>
/// The EHR signs every CDS Hooks call with a short JWT. These tests sign with a throwaway RSA key and serve its JWKS from
/// a fake handler, so nothing leaves the machine.
/// </summary>
public sealed class CdsJwtValidatorTests
{
    public const string Issuer = "https://ehr.synthetic.test";
    public const string JwksUrl = "https://ehr.synthetic.test/.well-known/jwks.json";
    public const string Audience = "https://careloop.synthetic.test/cds-services/careloop-care-gaps";

    private readonly SigningKey key = SigningKey.Create();

    [Fact]
    public async Task a_token_signed_by_a_trusted_ehr_for_this_endpoint_is_accepted()
    {
        var (validator, _) = Validator();

        Assert.Equal(Issuer, await validator.ValidateAsync(Bearer(key.Sign()), Audience, TestContext.Current.CancellationToken));
    }

    [Theory]
    [Trait("Category", "EdgeCase")]
    [InlineData("missing")]
    [InlineData("not a jwt")]
    [InlineData("alg-none")]
    [InlineData("hmac")]
    [InlineData("untrusted-issuer")]
    [InlineData("wrong-audience")]
    [InlineData("expired")]
    [InlineData("lifetime-over-five-minutes")]
    [InlineData("foreign-jku")]
    [InlineData("other-key")]
    [InlineData("no-jti")]
    public async Task EC_CDS_001_a_call_without_a_valid_ehr_signature_is_refused(string variant)
    {
        var (validator, _) = Validator();
        var header = variant switch
        {
            "missing" => null,
            "not a jwt" => "Bearer abc.def",
            "alg-none" => Bearer(Unsigned()),
            "hmac" => Bearer(Hmac()),
            "untrusted-issuer" => Bearer(key.Sign(issuer: "https://evil.synthetic.test")),
            "wrong-audience" => Bearer(key.Sign(audience: "https://careloop.synthetic.test/cds-services/other")),
            "expired" => Bearer(key.Sign(issuedAt: DateTime.UtcNow.AddMinutes(-20), expires: DateTime.UtcNow.AddMinutes(-15))),
            "lifetime-over-five-minutes" => Bearer(key.Sign(expires: DateTime.UtcNow.AddMinutes(30))),
            "foreign-jku" => Bearer(key.Sign(jku: "https://evil.synthetic.test/jwks.json")),
            "other-key" => Bearer(SigningKey.Create().Sign()),
            "no-jti" => Bearer(key.Sign(jti: null)),
            _ => throw new ArgumentOutOfRangeException(nameof(variant)),
        };

        Assert.Null(await validator.ValidateAsync(header, Audience, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_007_a_replayed_token_is_refused_the_second_time()
    {
        var (validator, _) = Validator();
        var token = Bearer(key.Sign());

        Assert.NotNull(await validator.ValidateAsync(token, Audience, TestContext.Current.CancellationToken));
        Assert.Null(await validator.ValidateAsync(token, Audience, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task the_key_set_is_fetched_once_and_cached()
    {
        var (validator, jwks) = Validator();

        await validator.ValidateAsync(Bearer(key.Sign()), Audience, TestContext.Current.CancellationToken);
        await validator.ValidateAsync(Bearer(key.Sign()), Audience, TestContext.Current.CancellationToken);

        Assert.Equal(1, jwks.Calls);
    }

    [Fact]
    public async Task an_unknown_key_id_cannot_force_a_key_set_download_on_every_call()
    {
        var (validator, jwks) = Validator();

        for (var i = 0; i < 5; i++)
        {
            await validator.ValidateAsync(Bearer(SigningKey.Create().Sign()), Audience, TestContext.Current.CancellationToken);
        }

        Assert.Equal(2, jwks.Calls);
    }

    private (CdsJwtValidator Validator, JwksHandler Jwks) Validator()
    {
        var jwks = new JwksHandler(key.Jwks());
        var options = Options.Create(new CdsHooksOptions { TrustedClients = [new CdsHooksOptions.TrustedClient { Issuer = Issuer, JwksUrl = JwksUrl }] });
        return (new CdsJwtValidator(new SingleClientFactory(jwks), new MemoryCache(new MemoryCacheOptions()), options, TimeProvider.System), jwks);
    }

    private static string Bearer(string token) => $"Bearer {token}";

    private static string Unsigned() =>
        $"{B64("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{B64(Claims())}.";

    private static string Hmac()
    {
        var handler = new JsonWebTokenHandler();
        return handler.CreateToken(Claims(), new SigningCredentials(new SymmetricSecurityKey(new byte[64]), SecurityAlgorithms.HmacSha384));
    }

    private static string Claims() => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["iss"] = Issuer, ["aud"] = Audience, ["jti"] = Guid.NewGuid().ToString(),
        ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ["exp"] = DateTimeOffset.UtcNow.AddMinutes(4).ToUnixTimeSeconds(),
    });

    private static string B64(string s) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(s));
}

/// <summary>A throwaway RS384 key with a key id, able to sign CDS Hooks JWTs and publish itself as a JWKS.</summary>
public sealed class SigningKey
{
    private readonly RsaSecurityKey key;

    private SigningKey(RsaSecurityKey key) => this.key = key;

    public static SigningKey Create() => new(new RsaSecurityKey(RSA.Create(2048)) { KeyId = Guid.NewGuid().ToString("N") });

    public string Sign(
        string issuer = CdsJwtValidatorTests.Issuer, string audience = CdsJwtValidatorTests.Audience, string? jti = "default",
        DateTime? issuedAt = null, DateTime? expires = null, string? jku = CdsJwtValidatorTests.JwksUrl)
    {
        var iat = issuedAt ?? DateTime.UtcNow;
        var claims = new Dictionary<string, object> { ["iss"] = issuer, ["aud"] = audience };
        if (jti is not null)
        {
            claims["jti"] = jti == "default" ? Guid.NewGuid().ToString() : jti;
        }

        var header = new Dictionary<string, object>();
        if (jku is not null)
        {
            header["jku"] = jku;
        }

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            AdditionalHeaderClaims = header,
            IssuedAt = iat,
            NotBefore = iat,
            Expires = expires ?? iat.AddMinutes(4),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha384),
        });
    }

    public string Jwks()
    {
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(key.Rsa.ExportParameters(false)) { KeyId = key.KeyId });
        jwk.Alg = SecurityAlgorithms.RsaSha384;
        jwk.Use = "sig";
        return JsonSerializer.Serialize(new { keys = new[] { new { jwk.Kty, jwk.Kid, jwk.Alg, jwk.Use, jwk.N, jwk.E } } }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }
}

public sealed class JwksHandler(string body) : HttpMessageHandler
{
    public int Calls { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}

public sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}
