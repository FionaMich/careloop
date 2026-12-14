using CareLoop.EpicIntegration.Api;
using CareLoop.EpicIntegration.Domain;
using CareLoop.EpicIntegration.Infrastructure;
using CareLoop.Platform;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Http.Resilience;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<EpicIntegrationDb>(new CareLoopServiceOptions { ServiceName = "epic-integration" });
builder.Services.AddOptions<EpicOptions>().BindConfiguration("Epic").ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
// Keys live in this service's own database, not the pod's file system, so tokens survive restarts and scale-out.
// shortcut: keys are stored unwrapped, enough for the Compose stack; wrap them with Key Vault (ProtectKeysWithAzureKeyVault) before AKS production.
builder.Services.AddDataProtection().SetApplicationName("careloop-epic-integration").PersistKeysToDbContext<EpicIntegrationDb>();
builder.Services.AddSingleton<TokenProtector>();
builder.Services.AddScoped<EpicSync>();
builder.Services.AddExceptionHandler<EpicExceptionHandler>();
builder.Services.AddHostedService<PollingWorker>();

// One resilient "epic" client for FHIR reads and the SMART endpoints: 10 s per attempt, 3 retries with jitter on
// 5xx, 429 and transport errors (Retry-After honoured), circuit breaker over a 30 s window.
var retryDelay = builder.Configuration.GetValue<TimeSpan?>("Epic:RetryDelay") ?? TimeSpan.FromSeconds(1);
builder.Services.AddHttpClient("epic").AddStandardResilienceHandler(resilience =>
{
    resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);
    resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(45);
    resilience.Retry.MaxRetryAttempts = 3;
    resilience.Retry.Delay = retryDelay;
    resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient<EpicFhirClient>("epic");
builder.Services.AddHttpClient<SmartClient>("epic");
builder.Services.AddSingleton<BackendTokenClient>();

// CDS Hooks: the EHR's JWT is checked against its allow-listed JWKS; Hermes answers SNOMED CT subsumption when configured.
// Epic FHIR MCP server for CareLoop's own agents: read-only tools, patient from the verified session header.
builder.Services.AddEpicMcp();
// The CareLoop Connector for Epic's AI assistants: read-only, patient from the open Epic chart (ADR 0016).
builder.Services.AddCareLoopConnector(builder.Configuration);

builder.Services.AddOptions<CdsHooksOptions>().BindConfiguration("CdsHooks");
builder.Services.AddSingleton<CdsJwtValidator>();
builder.Services.AddHttpClient(CdsJwtValidator.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(5));
var hermesUrl = builder.Configuration["CdsHooks:HermesUrl"];
if (string.IsNullOrEmpty(hermesUrl))
{
    builder.Services.AddSingleton<ITerminology, NoTerminology>();
}
else
{
    // A card is shown while the chart opens, so a slow terminology server is skipped rather than waited for.
    builder.Services.AddHttpClient<ITerminology, HermesTerminology>(http => http.BaseAddress = new Uri(hermesUrl.TrimEnd('/') + "/"))
        .AddStandardResilienceHandler(r =>
        {
            r.AttemptTimeout.Timeout = TimeSpan.FromSeconds(1);
            r.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(3);
            r.Retry.MaxRetryAttempts = 1;
        });
}

var app = builder.Build();
app.MapCareLoopDefaults().MapEpicIntegrationApi();
app.MapCdsHooks();
app.MapEpicMcp();
app.MapCareLoopConnector();

await app.RunAsync();
return 0;

public partial class Program;
