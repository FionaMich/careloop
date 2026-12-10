using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using Azure.Core;
using Azure.Identity;
using CareLoop.Platform.Data;
using CareLoop.Platform.Logging;
using CareLoop.Platform.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Wolverine;
using Wolverine.AzureServiceBus;
using Wolverine.Configuration;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;
using Wolverine.RabbitMQ;

namespace CareLoop.Platform;

public sealed class CareLoopServiceOptions
{
    /// <summary>Kebab-case service name, for example <c>care-record</c>. Names the exchange, queues and telemetry.</summary>
    public required string ServiceName { get; init; }

    /// <summary>Apply EF Core migrations before the host starts. Local and test use only; the cluster runs a migration job.</summary>
    public bool MigrateOnStartup { get; set; }

    public IReadOnlyList<string> CanaryValues { get; set; } = Canary.Values;

    /// <summary>The one inbox this service listens on and the exchanges (topics) it takes events from. Null for publish-only services.</summary>
    public Inbox? Inbox { get; set; }

    public string ExchangeName => $"careloop.{ServiceName}";
}

/// <summary>An inbox queue bound to other services' exchanges: a RabbitMQ queue locally, a Service Bus subscription of the same name on each topic in the cloud.</summary>
public sealed record Inbox(string Queue, params string[] Exchanges);

/// <summary>
/// Configuration keys every service reads: <c>ConnectionStrings:Database</c> (least-privilege app login),
/// <c>ConnectionStrings:Migrations</c> (schema owner, only with MigrateOnStartup), <c>RabbitMq:Uri</c> (local) or
/// <c>ServiceBus:Namespace</c> (cloud; the pod's workload identity signs in), <c>Database:EntraAuth</c> (true in the cloud:
/// the connection string has no password and the workload identity's token is used instead),
/// <c>MigrateOnStartup</c>, <c>CANARY_VALUES</c> and <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>.
/// </summary>
public static class CareLoopService
{
    private const string ReadyTag = "ready";

    public static WebApplicationBuilder AddCareLoopService<TDb>(this WebApplicationBuilder builder, CareLoopServiceOptions options)
        where TDb : CareLoopDbContext
    {
        var config = builder.Configuration;
        var entraAuth = config.GetValue<bool>("Database:EntraAuth");
        var database = DataSourceFor(Required(config.GetConnectionString("Database"), "ConnectionStrings:Database"), entraAuth);
        var serviceBus = config["ServiceBus:Namespace"];
        var rabbitMq = serviceBus is null ? new Uri(Required(config["RabbitMq:Uri"], "RabbitMq:Uri")) : null;
        options.MigrateOnStartup |= config.GetValue<bool>("MigrateOnStartup");

        builder.AddTelemetry(options);

        builder.Services.AddProblemDetails();
        // A malformed body is the caller's fault: answer 400 in every environment instead of throwing in Development.
        builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
        builder.Services.AddExceptionHandler<ConflictExceptionHandler>();
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddOpenApi();
        builder.Services.AddHttpLogging(o =>
        {
            // Allow-list: never bodies, headers or query strings, which can carry patient data. Paths carry ids only.
            o.LoggingFields = HttpLoggingFields.RequestMethod | HttpLoggingFields.RequestPath |
                              HttpLoggingFields.ResponseStatusCode | HttpLoggingFields.Duration;
            o.CombineLogs = true;
        });

        builder.Services.AddDbContextWithWolverineIntegration<TDb>(db => UseDatabase(db, database), CareLoopDbContext.WolverineSchema);
        if (options.MigrateOnStartup)
        {
            var migrations = config.GetConnectionString("Migrations") is { } owner ? DataSourceFor(owner, entraAuth) : database;
            builder.Services.AddHostedService(sp => new MigrateOnStartup<TDb>(sp, migrations));
        }

        var health = builder.Services.AddHealthChecks().AddDbContextCheck<TDb>("postgres", tags: [ReadyTag]);
        if (rabbitMq is not null)
        {
            health.AddCheck("rabbitmq", new RabbitMqHealthCheck(rabbitMq), tags: [ReadyTag]);
        }

        builder.Host.UseWolverine(opts =>
        {
            opts.ServiceName = options.ServiceName;
            opts.ApplicationAssembly = typeof(TDb).Assembly;
            // Enums travel as names, so reordering an enum never changes the meaning of a stored or queued event.
            opts.UseSystemTextJsonForSerialization(json => json.Converters.Add(new JsonStringEnumConverter()));
            opts.PersistMessagesWithPostgresql(database, CareLoopDbContext.WolverineSchema);
            opts.UseEntityFrameworkCoreTransactions();
            opts.Policies.AutoApplyTransactions();
            opts.Policies.UseDurableOutboxOnAllSendingEndpoints();
            opts.Policies.UseDurableInboxOnAllListeners();
            opts.Policies.OnAnyException()
                .RetryWithCooldown(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2))
                .Then.MoveToErrorQueue();

            if (rabbitMq is not null)
            {
                opts.UseRabbitMq(rabbitMq)
                    .AutoProvision()
                    .CustomizeDeadLetterQueueing(new DeadLetterQueue($"{options.ExchangeName}.dead-letter"));
                opts.Publish(rule =>
                {
                    rule.MessagesImplementing<IntegrationEvent>();
                    rule.ToRabbitExchange(options.ExchangeName);
                });
                if (options.Inbox is { } inbox)
                {
                    var rabbit = opts.ConfigureRabbitMq();
                    foreach (var exchange in inbox.Exchanges)
                    {
                        rabbit.BindExchange(exchange).ToQueue(inbox.Queue);
                    }

                    // Sequential keeps one patient's events in order on this replica; shard by patient id when one consumer is too slow.
                    opts.ListenToRabbitQueue(inbox.Queue).Sequential();
                }
            }
            else
            {
                // Topics and subscriptions are created by Terraform (infra/modules/messaging); the identity can only send and receive.
                // Service Bus has its own dead-letter queue per subscription, so no custom dead-letter endpoint here.
                opts.UseAzureServiceBus(serviceBus!, new DefaultAzureCredential()).SystemQueuesAreEnabled(false);
                opts.Publish(rule =>
                {
                    rule.MessagesImplementing<IntegrationEvent>();
                    rule.ToAzureServiceBusTopic(options.ExchangeName);
                });
                if (options.Inbox is { } inbox)
                {
                    foreach (var exchange in inbox.Exchanges)
                    {
                        opts.ListenToAzureServiceBusSubscription(inbox.Queue).FromTopic(exchange).TopicIsExternallyOwned().Sequential();
                    }
                }
            }
        });

        return builder;
    }

    /// <summary>Error handling, request logging, health, OpenAPI; returns the <c>/v1</c> group for the service's endpoints.</summary>
    public static RouteGroupBuilder MapCareLoopDefaults(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseHttpLogging();

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) });
        app.MapOpenApi();
        if (app.Environment.IsDevelopment())
        {
            app.MapScalarApiReference();
        }

        return app.MapGroup("/v1");
    }

    /// <summary>Default per-process pool cap, so one hot service cannot take every slot on the shared Postgres server (53300).</summary>
    public const int DefaultMaxPoolSize = 20;

    public static void UseDatabase(DbContextOptionsBuilder db, string connectionString) =>
        UseDatabase(db, DataSourceFor(connectionString, entraAuth: false));

    public static void UseDatabase(DbContextOptionsBuilder db, NpgsqlDataSource dataSource) =>
        db.UseNpgsql(dataSource).UseSnakeCaseNamingConvention();

    private const string PostgresTokenScope = "https://ossrdbms-aad.database.windows.net/.default";
    private static readonly ConcurrentDictionary<string, NpgsqlDataSource> DataSources = new();

    /// <summary>
    /// One pooled data source per connection string. With <paramref name="entraAuth"/> the password is an Entra token for the
    /// pod's workload identity, refreshed before it expires, so no database password exists anywhere.
    /// </summary>
    public static NpgsqlDataSource DataSourceFor(string connectionString, bool entraAuth) =>
        DataSources.GetOrAdd($"{entraAuth}|{WithPoolCap(connectionString)}", _ =>
        {
            var source = new NpgsqlDataSourceBuilder(WithPoolCap(connectionString));
            if (entraAuth)
            {
                var credential = new DefaultAzureCredential();
                source.UsePeriodicPasswordProvider(
                    async (_, ct) => (await credential.GetTokenAsync(new TokenRequestContext([PostgresTokenScope]), ct)).Token,
                    successRefreshInterval: TimeSpan.FromMinutes(45),
                    failureRefreshInterval: TimeSpan.FromSeconds(10));
            }

            return source.Build();
        });

    public static string WithPoolCap(string connectionString)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        if (!connectionString.Contains("Pool Size", StringComparison.OrdinalIgnoreCase) && !connectionString.Contains("MaxPoolSize", StringComparison.OrdinalIgnoreCase))
        {
            builder.MaxPoolSize = DefaultMaxPoolSize;
        }

        return builder.ConnectionString;
    }

    private static void AddTelemetry(this WebApplicationBuilder builder, CareLoopServiceOptions options)
    {
        var canaries = options.CanaryValues.Concat(PatientDataScrubber.ParseList(builder.Configuration["CANARY_VALUES"]));
        var otlp = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        // Every log line goes through OpenTelemetry so the scrubber runs before every sink, the console included.
        builder.Logging.ClearProviders();
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(options.ServiceName))
            .WithTracing(t =>
            {
                t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddNpgsql().AddSource("Wolverine");
                if (otlp)
                {
                    t.AddOtlpExporter();
                }
            })
            .WithMetrics(m =>
            {
                m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation().AddMeter("Wolverine");
                if (otlp)
                {
                    m.AddOtlpExporter();
                }
            })
            .WithLogging(
                l =>
                {
                    l.AddProcessor(new PatientDataScrubber(canaries));
                    if (otlp)
                    {
                        l.AddOtlpExporter();
                    }
                    else
                    {
                        l.AddConsoleExporter();
                    }
                },
                o =>
                {
                    o.IncludeFormattedMessage = true;
                    o.IncludeScopes = true;
                    o.ParseStateValues = true;
                });
    }

    private static string Required(string? value, string key) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Missing configuration value '{key}'.") : value;

    private sealed class MigrateOnStartup<TDb>(IServiceProvider services, NpgsqlDataSource dataSource) : IHostedLifecycleService
        where TDb : DbContext
    {
        // StartingAsync runs before any hosted service's StartAsync, so the schema exists before Wolverine starts.
        public async Task StartingAsync(CancellationToken cancellationToken)
        {
            var builder = new DbContextOptionsBuilder<TDb>();
            UseDatabase(builder, dataSource);
            await using var db = ActivatorUtilities.CreateInstance<TDb>(services, builder.Options);
            await db.Database.MigrateAsync(cancellationToken);
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
