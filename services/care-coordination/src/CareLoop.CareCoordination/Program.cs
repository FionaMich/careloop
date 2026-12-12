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

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<CohortBackfill>();

var app = builder.Build();
app.MapCareLoopDefaults().MapCareCoordinationApi();

// --seed-cohort: start the host (migrations), write a year of synthetic cohort cases, exit.
if (args.Contains("--seed-cohort"))
{
    await app.StartAsync();
    await using (var scope = app.Services.CreateAsyncScope())
    {
        await scope.ServiceProvider.GetRequiredService<CohortBackfill>().RunAsync(CancellationToken.None);
    }

    await app.StopAsync();
    return 0;
}

await app.RunAsync();
return 0;

public partial class Program;
