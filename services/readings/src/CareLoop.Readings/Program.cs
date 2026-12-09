using CareLoop.Platform;
using CareLoop.Readings.Api;
using CareLoop.Readings.Infrastructure;
using Wolverine;
using Wolverine.RabbitMQ;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<ReadingsDb>(new CareLoopServiceOptions { ServiceName = "readings" });
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ReadingCommands>();
builder.Services.AddScoped<Seeder>();
builder.Services.ConfigureWolverine(opts =>
{
    // Enrolments come from care-record. Sequential keeps one patient's events in order on this replica.
    opts.ConfigureRabbitMq().BindExchange(Subscriptions.CareRecordExchange).ToQueue(Subscriptions.CareRecordQueue);
    opts.ListenToRabbitQueue(Subscriptions.CareRecordQueue).Sequential();
});

var app = builder.Build();
app.MapCareLoopDefaults().MapReadingsApi();

// --seed: start the host (migrations, outbox), record the synthetic readings, flush their events, exit.
if (args.Contains("--seed"))
{
    await app.StartAsync();
    await using (var scope = app.Services.CreateAsyncScope())
    {
        await scope.ServiceProvider.GetRequiredService<Seeder>().SeedAsync(CancellationToken.None);
    }

    await app.StopAsync();
    return 0;
}

await app.RunAsync();
return 0;

public partial class Program;

public static class Subscriptions
{
    public const string CareRecordExchange = "careloop.care-record";
    public const string CareRecordQueue = "readings.care-record";
}
