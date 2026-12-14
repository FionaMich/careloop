using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace CareLoop.Gateway.Tests;

public class GatewayTests
{
    static async Task<JsonElement> Problem(HttpResponseMessage r)
    {
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Routes_strip_the_prefix_and_forward_traceparent()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = new GatewayFactory(GatewayFactory.Clusters(up.Address));
        var client = f.CreateClient();

        var r = await client.GetAsync("/care-record/patients/42");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("upstream-ok", await r.Content.ReadAsStringAsync());
        Assert.Equal("/patients/42", Assert.Single(up.Paths));
        Assert.True(up.Requests[0].ContainsKey("traceparent"), "traceparent must reach the upstream");
    }

    [Fact, Trait("Category", "EdgeCase")]
    public async Task EC_SVC_002_upstream_timeout_returns_504_with_trace_id()
    {
        await using var up = await FakeUpstream.StartAsync();
        var s = GatewayFactory.Clusters(up.Address);
        s["ReverseProxy:Clusters:care-record:HttpRequest:ActivityTimeout"] = "00:00:01";
        await using var f = new GatewayFactory(s);

        var r = await f.CreateClient().GetAsync("/care-record/slow");

        Assert.Equal(HttpStatusCode.GatewayTimeout, r.StatusCode);
        var p = await Problem(r);
        Assert.False(string.IsNullOrEmpty(p.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("upstream-ok", p.ToString());
    }

    [Fact, Trait("Category", "EdgeCase")]
    public async Task EC_SVC_001_one_service_down_others_still_routed()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = new GatewayFactory(GatewayFactory.Clusters(careRecord: up.Address, readings: "http://127.0.0.1:1"));
        var client = f.CreateClient();

        var dead = await client.GetAsync("/readings/anything");
        var alive = await client.GetAsync("/care-record/anything");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, dead.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Problem(dead)).GetProperty("traceId").GetString()));
        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
    }

    [Fact]
    public async Task Live_is_always_200_and_ready_reports_each_service_by_name_only()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = new GatewayFactory(GatewayFactory.Clusters(careRecord: up.Address));
        var client = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);

        var ready = await client.GetAsync("/health/ready");
        var body = await ready.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        var services = JsonDocument.Parse(body).RootElement.GetProperty("services");
        Assert.Equal("up", services.GetProperty("care-record").GetString());
        Assert.Equal("down", services.GetProperty("readings").GetString());
        Assert.DoesNotContain("SHOULD-NEVER-APPEAR", body);
    }

    [Fact]
    public async Task Rate_limit_returns_429_problem_details()
    {
        await using var up = await FakeUpstream.StartAsync();
        var s = GatewayFactory.Clusters(up.Address);
        s["Gateway:RateLimit:PerMinute"] = "2";
        await using var f = new GatewayFactory(s);
        var client = f.CreateClient();

        await client.GetAsync("/care-record/a");
        await client.GetAsync("/care-record/a");
        var r = await client.GetAsync("/care-record/a");

        Assert.Equal(HttpStatusCode.TooManyRequests, r.StatusCode);
        await Problem(r);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public async Task Body_over_1MB_is_refused_with_413_and_never_reaches_the_upstream()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = new GatewayFactory(GatewayFactory.Clusters(up.Address));

        var r = await f.CreateClient().PostAsync("/care-record/x", new ByteArrayContent(new byte[1024 * 1024 + 1]));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, r.StatusCode);
        Assert.Empty(up.Paths);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = new GatewayFactory(GatewayFactory.Clusters(up.Address));

        var r = await f.CreateClient().GetAsync("/care-record/x");

        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.False(r.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Request_log_has_route_status_and_trace_id_but_never_the_query_string()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = new GatewayFactory(GatewayFactory.Clusters(up.Address));

        await f.CreateClient().GetAsync("/care-record/x?nhs=SECRET-123");

        var lines = f.Logs.Lines.ToArray();
        Assert.DoesNotContain(lines, l => l.Contains("SECRET-123"));
        var line = Assert.Single(lines, l => l.StartsWith("gateway "));
        Assert.Contains("GET", line);
        Assert.Contains("200", line);
        Assert.Contains("care-record", line);
    }

    static readonly SymmetricSecurityKey Key = new(Encoding.UTF8.GetBytes("test-signing-key-test-signing-key-123456"));

    static string Token(params string[] roles) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = "test", Audience = "careloop-gateway",
        Claims = roles.Length == 0 ? null : new Dictionary<string, object> { ["roles"] = roles },
        Expires = DateTime.UtcNow.AddMinutes(5),
        SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
    });

    static GatewayFactory AuthFactory(string upstream, bool enabled, string epic = "http://127.0.0.1:1")
    {
        var s = GatewayFactory.Clusters(upstream);
        s["ReverseProxy:Clusters:epic-integration:Destinations:primary:Address"] = epic;
        s["Gateway:Auth:Enabled"] = enabled.ToString();
        return new GatewayFactory(s, services => services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
        {
            o.Authority = null;
            o.Audience = "careloop-gateway";
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = "test", ValidAudience = "careloop-gateway", IssuerSigningKey = Key,
            };
        }));
    }

    [Fact]
    public async Task Auth_disabled_lets_anonymous_requests_through()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = AuthFactory(up.Address, enabled: false);

        Assert.Equal(HttpStatusCode.OK, (await f.CreateClient().GetAsync("/care-record/x")).StatusCode);
    }

    [Fact]
    public async Task Auth_enabled_refuses_missing_and_bad_tokens_but_keeps_health_anonymous()
    {
        await using var up = await FakeUpstream.StartAsync();
        await using var f = AuthFactory(up.Address, enabled: true);
        var client = f.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/care-record/x")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/care-record/x")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Empty(up.Paths);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/care-record/x")).StatusCode);
    }

    [Fact]
    public async Task Cds_hooks_pass_the_gateway_without_an_entra_token_because_epic_integration_checks_the_ehr_jwt()
    {
        await using var up = await FakeUpstream.StartAsync();
        var s = GatewayFactory.Clusters("http://127.0.0.1:1");
        s["ReverseProxy:Clusters:epic-integration:Destinations:primary:Address"] = up.Address;
        s["Gateway:Auth:Enabled"] = "true";
        await using var f = new GatewayFactory(s);

        Assert.Equal(HttpStatusCode.OK, (await f.CreateClient().GetAsync("/cds-services", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal("/cds-services", up.Paths.Single());
    }

    static string BackendLink() => $"/epic-integration/v1/patients/{Guid.NewGuid()}/epic/backend-link";

    [Fact]
    public async Task EC_EPIC_009_backend_link_is_refused_while_gateway_sign_in_is_off_and_other_epic_routes_still_pass()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var up = await FakeUpstream.StartAsync();
        await using var f = AuthFactory("http://127.0.0.1:1", enabled: false, epic: up.Address);
        var client = f.CreateClient();

        var link = await client.PostAsync(BackendLink(), JsonContent.Create(new { epicPatientId = "eSynthetic1" }), ct);
        Assert.Equal(HttpStatusCode.Unauthorized, link.StatusCode);
        Assert.Empty(up.Paths);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/epic-integration/v1/smart/authorize", ct)).StatusCode);
        Assert.Equal("/v1/smart/authorize", up.Paths.Single());
    }

    [Fact]
    public async Task EC_EPIC_009_backend_link_needs_the_care_team_role_when_sign_in_is_on()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var up = await FakeUpstream.StartAsync();
        await using var f = AuthFactory("http://127.0.0.1:1", enabled: true, epic: up.Address);
        var client = f.CreateClient();
        var path = BackendLink();
        HttpRequestMessage Post(string token) => new(HttpMethod.Post, path)
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) },
            Content = JsonContent.Create(new { epicPatientId = "eSynthetic1" }),
        };

        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Post(Token()), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Post(Token("Patient")), ct)).StatusCode);
        Assert.Empty(up.Paths);

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Post(Token("CareTeam")), ct)).StatusCode);
        Assert.Equal(path["/epic-integration".Length..], up.Paths.Single());
    }
}
