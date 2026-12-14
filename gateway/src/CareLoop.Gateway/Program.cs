using System.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Model;

if (args.Contains("--healthcheck"))
{
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        return (await http.GetAsync("http://127.0.0.1:8080/health/live")).IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException) { return 1; }
    catch (TaskCanceledException) { return 1; }
}

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = Gateway.MaxBodyBytes;
});

builder.Services.AddProblemDetails();
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddHttpClient("ready").ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(2));

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("careloop-gateway"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter());

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
// Binds Authority and Audience straight onto the JWT options (Enabled is ignored).
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Bind(builder.Configuration.GetSection("Gateway:Auth"));
builder.Services.AddOptions<AuthorizationOptions>().Configure<IConfiguration>((o, cfg) =>
{
    var enabled = cfg.GetValue<bool>("Gateway:Auth:Enabled");
    o.AddPolicy("gateway", p =>
    {
        if (enabled) p.RequireAuthenticatedUser();
        else p.RequireAssertion(_ => true);
    });
    // A backend link lets CareLoop read any chart the Epic backend app may read (ADR 0020), so it needs the Entra app
    // role CareTeam and stays shut while gateway sign-in is off.
    o.AddPolicy("care-team", p =>
    {
        if (enabled) p.RequireAssertion(c => c.User.IsInRole("CareTeam") || c.User.HasClaim("roles", "CareTeam"));
        else p.RequireAssertion(_ => false);
    });
});
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.OnRejected = (ctx, _) => { ctx.HttpContext.Response.StatusCode = 429; return ValueTask.CompletedTask; };
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/health")) return RateLimitPartition.GetNoLimiter("health");
        var limit = ctx.RequestServices.GetRequiredService<IConfiguration>().GetValue("Gateway:RateLimit:PerMinute", 100);
        var client = ctx.User.FindFirst("azp")?.Value ?? ctx.User.FindFirst("appid")?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(client, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0,
        });
    });
});

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    var sw = Stopwatch.StartNew();
    try { await next(); }
    finally
    {
        var route = ctx.Features.Get<IReverseProxyFeature>()?.Route.Config.RouteId ?? ctx.Request.Path.Value;
        app.Logger.LogInformation("gateway {Method} {Route} {Status} {DurationMs}ms trace={TraceId}",
            ctx.Request.Method, route, ctx.Response.StatusCode, sw.ElapsedMilliseconds, Activity.Current?.TraceId.ToString() ?? ctx.TraceIdentifier);
    }
});

app.Use((ctx, next) =>
{
    ctx.Response.OnStarting(() =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["Referrer-Policy"] = "no-referrer";
        h["X-Frame-Options"] = "DENY";
        h.Remove("Server");
        return Task.CompletedTask;
    });
    return next();
});

// Turns every empty 4xx/5xx (504, 503, 429, 401, 413) into RFC 9457 ProblemDetails with traceId.
app.UseStatusCodePages();

// Kestrel enforces the limit on chunked bodies; this stops oversized declared bodies before any proxying.
app.Use((ctx, next) =>
{
    if (ctx.Request.ContentLength > Gateway.MaxBodyBytes) { ctx.Response.StatusCode = 413; return Task.CompletedTask; }
    return next();
});

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", async (IProxyConfigProvider proxy, IHttpClientFactory http, CancellationToken ct) =>
{
    var client = http.CreateClient("ready");
    var checks = proxy.GetConfig().Clusters.ToDictionary(
        c => c.ClusterId,
        async c =>
        {
            try
            {
                var address = c.Destinations!.Values.First().Address.TrimEnd('/');
                using var r = await client.GetAsync($"{address}/health/ready", ct);
                return r.IsSuccessStatusCode;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
        });
    var services = new Dictionary<string, string>();
    foreach (var (name, task) in checks) services[name] = await task ? "up" : "down";
    var ok = services.Values.All(v => v == "up");
    return Results.Json(new { status = ok ? "ready" : "degraded", services }, statusCode: ok ? 200 : 503);
});

app.MapReverseProxy(proxy => proxy.Use(async (ctx, next) =>
{
    await next();
    // YARP reports an unreachable destination as 502; a dead service is 503 for callers.
    if (ctx.Features.Get<IForwarderErrorFeature>()?.Error == ForwarderError.Request && !ctx.Response.HasStarted)
        ctx.Response.StatusCode = 503;
}));

app.Run();
return 0;

public static class Gateway
{
    public const long MaxBodyBytes = 1024 * 1024;
}

public partial class Program { }
