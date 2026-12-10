using CareLoop.Platform;
using CareLoop.Readings.Api;
using CareLoop.Readings.Infrastructure;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
// Enrolments come from care-record; the inbox is a queue locally and a subscription on that topic in the cloud.
builder.AddCareLoopService<ReadingsDb>(new CareLoopServiceOptions
{
    ServiceName = "readings",
    Inbox = new Inbox(Subscriptions.CareRecordQueue, Subscriptions.CareRecordExchange),
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ReadingCommands>();
builder.Services.AddScoped<Seeder>();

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
