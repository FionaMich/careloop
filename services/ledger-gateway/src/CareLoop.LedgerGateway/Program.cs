using CareLoop.Platform;
using CareLoop.LedgerGateway.Api;
using CareLoop.LedgerGateway.Domain;
using CareLoop.LedgerGateway.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<LedgerGatewayDb>(new CareLoopServiceOptions { ServiceName = "ledger-gateway" });
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<PatientRefs>();

// Test doubles until the Fabric network and the Verified ID tenant exist (ADR 0018, ADR 0019). The MSP id is this
// organisation's identity; on Fabric it comes from the gateway's certificate, never from a request.
builder.Services.AddSingleton<InMemoryWorldState>();
builder.Services.AddSingleton<ILedger>(sp => new InMemoryLedger(
    sp.GetRequiredService<InMemoryWorldState>(), builder.Configuration["Ledger:Msp"] ?? "HospitalMSP", sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<FakeClinicianCredentials>();
builder.Services.AddSingleton<IClinicianCredentials>(sp => sp.GetRequiredService<FakeClinicianCredentials>());

var app = builder.Build();
app.MapCareLoopDefaults().MapLedgerGatewayApi();

await app.RunAsync();
return 0;

public partial class Program;
