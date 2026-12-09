using CareLoop.Platform;
using CareLoop.EpicIntegration.Api;
using CareLoop.EpicIntegration.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<EpicIntegrationDb>(new CareLoopServiceOptions { ServiceName = "epic-integration" });

var app = builder.Build();
app.MapCareLoopDefaults().MapEpicIntegrationApi();

await app.RunAsync();
return 0;

public partial class Program;
