using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CareLoop.Gateway.Tests;

/// <summary>A real Kestrel upstream on a random port that records what the gateway sent it.</summary>
public sealed class FakeUpstream : IAsyncDisposable
{
    readonly WebApplication _app;
    public string Address { get; }
    public List<IHeaderDictionary> Requests { get; } = new();
    public List<string> Paths { get; } = new();

    FakeUpstream(WebApplication app, string address) { _app = app; Address = address; }

    public static async Task<FakeUpstream> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        FakeUpstream? self = null;
        app.Map("/{**rest}", async (HttpContext ctx) =>
        {
            self!.Requests.Add(new HeaderDictionary(ctx.Request.Headers.ToDictionary(h => h.Key, h => h.Value)));
            self.Paths.Add(ctx.Request.Path + ctx.Request.QueryString);
            if (ctx.Request.Path.StartsWithSegments("/slow")) await Task.Delay(TimeSpan.FromSeconds(10), ctx.RequestAborted);
            if (ctx.Request.Path.StartsWithSegments("/health/ready")) return Results.Ok(new { patient = "SHOULD-NEVER-APPEAR" });
            return Results.Text("upstream-ok");
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        self = new FakeUpstream(app, address);
        return self;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

public sealed class LogSink : ILoggerProvider
{
    public List<string> Lines { get; } = new();
    public ILogger CreateLogger(string categoryName) => new L(Lines);
    public void Dispose() { }
    sealed class L(List<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { lock (lines) lines.Add(formatter(state, exception)); }
    }
}

public sealed class GatewayFactory(Dictionary<string, string?> settings, Action<IServiceCollection>? configure = null) : WebApplicationFactory<Program>
{
    public LogSink Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (k, v) in settings) builder.UseSetting(k, v);
        builder.ConfigureServices(s => configure?.Invoke(s));
        builder.ConfigureLogging(l => l.AddProvider(Logs));
    }

    public static Dictionary<string, string?> Clusters(string careRecord, string readings = "http://127.0.0.1:1", string coordination = "http://127.0.0.1:1") => new()
    {
        ["ReverseProxy:Clusters:care-record:Destinations:primary:Address"] = careRecord,
        ["ReverseProxy:Clusters:readings:Destinations:primary:Address"] = readings,
        ["ReverseProxy:Clusters:care-coordination:Destinations:primary:Address"] = coordination,
    };
}
