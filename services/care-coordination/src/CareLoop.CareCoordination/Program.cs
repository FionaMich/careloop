using CareLoop.Platform;
using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Contracts;
using CareLoop.CareCoordination.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
// One inbox bound to the exchanges of the services whose events this one consumes (a subscription per topic on Service Bus).
builder.AddCareLoopService<CareCoordinationDb>(new CareLoopServiceOptions
{
    ServiceName = "care-coordination",
    Inbox = new Inbox(Inboxes.Queue, "careloop.care-record", "careloop.readings"),
});

var app = builder.Build();
app.MapCareLoopDefaults().MapCareCoordinationApi();

await app.RunAsync();
return 0;

public partial class Program;
