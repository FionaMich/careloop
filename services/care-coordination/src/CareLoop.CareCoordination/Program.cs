using CareLoop.Platform;
using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<CareCoordinationDb>(new CareLoopServiceOptions { ServiceName = "care-coordination" });

var app = builder.Build();
app.MapCareLoopDefaults().MapCareCoordinationApi();

await app.RunAsync();
return 0;

public partial class Program;
