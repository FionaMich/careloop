using CareLoop.Platform;
using CareLoop.ServiceNamePascal.Api;
using CareLoop.ServiceNamePascal.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<ServiceNamePascalDb>(new CareLoopServiceOptions { ServiceName = "servicename-kebab" });

var app = builder.Build();
app.MapCareLoopDefaults().MapServiceNamePascalApi();

await app.RunAsync();
return 0;

public partial class Program;
