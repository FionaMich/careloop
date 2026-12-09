using CareLoop.Platform;
using CareLoop.Readings.Api;
using CareLoop.Readings.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<ReadingsDb>(new CareLoopServiceOptions { ServiceName = "readings" });

var app = builder.Build();
app.MapCareLoopDefaults().MapReadingsApi();

await app.RunAsync();
return 0;

public partial class Program;
