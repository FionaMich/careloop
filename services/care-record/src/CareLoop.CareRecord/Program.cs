using Microsoft.Extensions.Http.Resilience;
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

var ehrbase = builder.Configuration.GetSection("Ehrbase");
builder.Services.Configure<EhrbaseOptions>(ehrbase);
// POSTs are never retried: a retried commit could store the same review twice.
builder.Services.AddHttpClient<EhrbaseClient>((sp, http) =>
    {
        var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<EhrbaseOptions>>().Value;
        if (!string.IsNullOrWhiteSpace(options.BaseUrl))
        {
            EhrbaseClient.Configure(http, options);
        }
    })
    .AddStandardResilienceHandler(r =>
    {
        r.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);
        r.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(25);
        r.Retry.DisableForUnsafeHttpMethods();
    });
if (!string.IsNullOrWhiteSpace(ehrbase["BaseUrl"]) && !args.Contains("--seed") && !args.Contains("--seed-cohort"))
{
    builder.Services.AddHostedService<TemplateUploader>();
}

var app = builder.Build();
app.MapCareLoopDefaults().MapCareRecordApi();

// --seed: start the host (migrations, outbox), load the synthetic personas, flush their events, exit.
// --seed-cohort: the same for the thousand-patient synthetic cohort behind the journey chart.
if (args.Contains("--seed") || args.Contains("--seed-cohort"))
{
    await app.StartAsync();
    await using (var scope = app.Services.CreateAsyncScope())
    {
        var seeder = scope.ServiceProvider.GetRequiredService<Seeder>();
        await (args.Contains("--seed-cohort") ? seeder.SeedCohortAsync(CancellationToken.None) : seeder.SeedAsync(CancellationToken.None));
    }

    await app.StopAsync();
    return 0;
}

await app.RunAsync();
return 0;

public partial class Program;
