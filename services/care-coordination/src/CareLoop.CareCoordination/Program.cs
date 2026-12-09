using CareLoop.Platform;
using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Contracts;
using CareLoop.CareCoordination.Infrastructure;
using Wolverine;
using Wolverine.RabbitMQ;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<CareCoordinationDb>(new CareLoopServiceOptions { ServiceName = "care-coordination" });

// One inbox queue bound to the exchanges of the services whose events this one consumes. Sequential keeps
// per-patient order (an alert closes after it was raised); shard it by patient id when one consumer is too slow.
builder.Services.ConfigureWolverine(opts =>
{
    var rabbit = opts.ConfigureRabbitMq();
    rabbit.BindExchange("careloop.care-record").ToQueue(Inboxes.Queue);
    rabbit.BindExchange("careloop.readings").ToQueue(Inboxes.Queue);
    opts.ListenToRabbitQueue(Inboxes.Queue).Sequential();
});

var app = builder.Build();
app.MapCareLoopDefaults().MapCareCoordinationApi();

await app.RunAsync();
return 0;

public partial class Program;
