using System.Security.Cryptography;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>SMART Backend Services against a fake token endpoint. A throwaway P-384 key signs; nothing leaves the machine.</summary>
public sealed class BackendTokenClientTests : IDisposable
{
    private const string ClientId = "synthetic-backend-client";
    private const string JwksUrl = "https://careloop.synthetic.test/.well-known/epic-jwks.json";

    private readonly WireMockServer epic = WireMockServer.Start();
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
    private readonly ManualClock clock = new(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));

    private string TokenUrl => $"{epic.Url}/oauth2/token";

    [Fact]
    public async Task posts_client_credentials_with_an_ES384_assertion_Epic_can_verify()
    {
        Answer(200, """{"access_token":"synthetic-backend-access","token_type":"Bearer","expires_in":3600}""");

        var token = await Client().GetAccessTokenAsync(TestContext.Current.CancellationToken);

        Assert.Equal("synthetic-backend-access", token);
        var form = QueryHelpers.ParseQuery(Assert.Single(epic.LogEntries).RequestMessage!.Body);
        Assert.Equal("client_credentials", form["grant_type"]);
        Assert.Equal("urn:ietf:params:oauth:client-assertion-type:jwt-bearer", form["client_assertion_type"]);
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(form["client_assertion"].ToString(), new TokenValidationParameters
        {
            ValidIssuer = ClientId,
            ValidAudience = TokenUrl,
            IssuerSigningKey = new ECDsaSecurityKey(ECDsa.Create(key.ExportParameters(false))),
            LifetimeValidator = (_, _, _, _) => true,
        });
        Assert.True(result.IsValid, result.Exception?.Message);
        var jwt = (JsonWebToken)result.SecurityToken;
        Assert.Equal(("ES384", "synthetic-kid", JwksUrl, "JWT"), (jwt.Alg, jwt.Kid, jwt.GetHeaderValue<string>("jku"), jwt.Typ));
        Assert.Equal(ClientId, jwt.Subject);
        Assert.False(string.IsNullOrEmpty(jwt.Id));
        Assert.True(jwt.ValidTo - jwt.IssuedAt <= TimeSpan.FromMinutes(5), "Epic refuses an assertion that lives longer than five minutes");
    }

    [Fact]
    public async Task reuses_the_token_until_a_minute_before_it_expires()
    {
        Answer(200, """{"access_token":"synthetic-backend-access","expires_in":300}""");
        var client = Client();

        await client.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(3));
        await client.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        Assert.Single(epic.LogEntries);

        clock.Advance(TimeSpan.FromMinutes(1.5));
        await client.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, epic.LogEntries.Count());
    }

    [Fact]
    public async Task refuses_when_Epic_rejects_the_assertion_and_caches_nothing()
    {
        Answer(400, """{"error":"invalid_client"}""");
        var client = Client();

        var refused = await Assert.ThrowsAsync<SmartException>(() => client.GetAccessTokenAsync(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<SmartException>(() => client.GetAccessTokenAsync(TestContext.Current.CancellationToken));

        Assert.DoesNotContain("invalid_client", refused.Message);
        Assert.Equal(2, epic.LogEntries.Count());
    }

    private void Answer(int status, string body) => epic.Given(Request.Create().WithPath("/oauth2/token").UsingPost())
        .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json").WithBody(body));

    private BackendTokenClient Client() => new(new Factory(), Options.Create(new EpicOptions
    {
        Backend = new EpicOptions.BackendOptions
        {
            ClientId = ClientId,
            TokenUrl = TokenUrl,
            JwksUrl = JwksUrl,
            KeyId = "synthetic-kid",
            PrivateKeyPem = key.ExportECPrivateKeyPem(),
        },
    }), clock);

    public void Dispose()
    {
        epic.Dispose();
        key.Dispose();
    }

    private sealed class Factory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan by) => now += by;
    }
}
