using CareLoop.CareRecord.Api;
using CareLoop.CareRecord.Infrastructure;
using CareLoop.Platform;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<CareRecordDb>(new CareLoopServiceOptions { ServiceName = "care-record" });
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<CareRecordCommands>();
builder.Services.AddScoped<Seeder>();

var app = builder.Build();
app.MapCareLoopDefaults().MapCareRecordApi();

// --seed: start the host (migrations, outbox), load the synthetic personas, flush their events, exit.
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
