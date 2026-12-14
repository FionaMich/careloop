using System.Collections.Concurrent;
using CareLoop.Platform.Messaging;
using CareLoop.EpicIntegration.Api;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using DotNet.Testcontainers.Builders;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Wolverine;
using Wolverine.RabbitMQ;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>Integration test classes join this collection; unit tests stay outside it and never start Docker.</summary>
[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<IntegrationFixture>
{
    public const string Name = "integration";
}

/// <summary>
/// One real Postgres and one real RabbitMQ for every integration test. The service connects as its least-privilege
/// app login and migrates as its migrator login, exactly as in Compose, so every test also exercises the roles.
/// </summary>
public sealed class IntegrationFixture : IAsyncLifetime
{
    // Containers are reused across runs (WithReuse) and kept in RAM (tmpfs); Ryuk would delete them, and each container
    // create costs minutes on a shingled laptop disk. Run `docker rm -f $(docker ps -aq --filter label=org.testcontainers)` to reset.
    static IntegrationFixture() => Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");

    public const string Database = "epic_integration";
    public const string ProbeQueue = "epic-integration.probe";
    private const string AppPassword = "app-test";
    private const string MigratorPassword = "migrator-test";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:17")
        .WithDatabase(Database)
        // Test data is thrown away, so it lives in memory: no disk syncs, much faster on a laptop disk.
        .WithTmpfsMount("/var/lib/postgresql/data")
        .WithLabel("careloop.service", "epic-integration")
        .WithReuse(true)
        .Build();

    private readonly RabbitMqContainer rabbitMq = new RabbitMqBuilder("rabbitmq:4-management").WithTmpfsMount("/var/lib/rabbitmq").WithLabel("careloop.service", "epic-integration").WithReuse(true).Build();

    private WebApplicationFactory<Program>? factory;

    /// <summary>Every log record the service exported, flattened to text: message, attributes, scopes and exception.</summary>
    public ConcurrentQueue<string> ExportedLogs { get; } = new();

    public ProbeLedger Probe { get; } = new();

    /// <summary>Every event the service published to its own exchange, as consumed back from the probe queue.</summary>
    public ConcurrentQueue<IntegrationEvent> Published { get; } = new();

    /// <summary>The recorded Epic sandbox, shared by every test; tests keep apart by using their own Epic patient ids.</summary>
    public FakeEpic Epic { get; } = new();

    /// <summary>A throwaway P-384 key for the backend app; only this process ever sees it.</summary>
    public System.Security.Cryptography.ECDsa BackendKey { get; } = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);

    public const string CdsBaseUrl = "https://careloop.synthetic.test";

    /// <summary>The EHR's CDS Hooks signing key; its JWKS is served by the fake Epic server.</summary>
    public SigningKey CdsKey { get; } = SigningKey.Create();

    public string CdsJwksUrl => $"{Epic.Server.Url}/cds-jwks.json";

    public WebApplicationFactory<Program> App => factory ?? throw new InvalidOperationException("Fixture not started");

    public string AppConnectionString => ConnectionString($"{Database}_app_rw", AppPassword);

    public async ValueTask InitializeAsync()
    {
        // Sequential on purpose: parallel first starts race to create the Testcontainers reaper container.
        await postgres.StartAsync();
        await rabbitMq.StartAsync();
        // Copied after start, not at create time, so a reused container gets the current script too.
        await postgres.CopyAsync(await File.ReadAllBytesAsync("service-roles.sql"), "/sql/service-roles.sql");
        var roles = await postgres.ExecAsync(
        [
            "psql", "-U", "postgres", "-d", Database,
            "-v", $"service={Database}", "-v", $"app_password={AppPassword}", "-v", $"migrator_password={MigratorPassword}",
            "-f", "/sql/service-roles.sql",
        ]);
        if (roles.ExitCode != 0)
        {
            throw new InvalidOperationException($"service-roles.sql failed: {roles.Stderr}");
        }

        var exchange = "careloop.epic-integration";
        Epic.Server.Given(WireMock.RequestBuilders.Request.Create().WithPath("/cds-jwks.json").UsingGet())
            .RespondWith(WireMock.ResponseBuilders.Response.Create().WithHeader("Content-Type", "application/json").WithBody(CdsKey.Jwks()));
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting("ConnectionStrings:Database", AppConnectionString);
            web.UseSetting("ConnectionStrings:Migrations", ConnectionString($"{Database}_migrator", MigratorPassword));
            web.UseSetting("RabbitMq:Uri", rabbitMq.GetConnectionString());
            web.UseSetting("MigrateOnStartup", "true");
            web.UseSetting("Epic:ClientId", "synthetic-client-id");
            web.UseSetting("Epic:RedirectUri", "http://localhost:5173/smart/callback");
            web.UseSetting("Epic:RetryDelay", "00:00:00.050");
            web.UseSetting("Epic:Polling:Enabled", "false");
            web.UseSetting("Epic:Backend:ClientId", "synthetic-backend-client");
            web.UseSetting("Epic:Backend:TokenUrl", Epic.BackendTokenUrl);
            web.UseSetting("Epic:Backend:FhirBaseUrl", Epic.Issuer);
            web.UseSetting("Epic:Backend:JwksUrl", "https://careloop.synthetic.test/.well-known/epic-jwks.json");
            web.UseSetting("Epic:Backend:KeyId", "synthetic-kid");
            web.UseSetting("Epic:Backend:PrivateKeyPem", BackendKey.ExportECPrivateKeyPem());
            web.UseSetting("CdsHooks:PublicBaseUrl", CdsBaseUrl);
            web.UseSetting("CdsHooks:TrustedClients:0:Issuer", CdsJwtValidatorTests.Issuer);
            web.UseSetting("CdsHooks:TrustedClients:0:JwksUrl", CdsJwksUrl);
            web.UseSetting("CdsHooks:AllowedFhirServers:0", Epic.Issuer);
            web.UseSetting("CdsHooks:SmartLaunchUrl", "http://localhost:5173/launch");
            // The Connector reads readings and cases through the gateway; the fake Epic server stands in for it too.
            web.UseSetting("Connector:GatewayBaseUrl", Epic.Server.Url);
            // Every test shares one app and so one Epic circuit breaker; outage tests must not open it for the tests after them.
            web.ConfigureTestServices(services =>
                services.Configure<HttpStandardResilienceOptions>("epic-standard", o => o.CircuitBreaker.MinimumThroughput = int.MaxValue));
            web.ConfigureServices(services =>
            {
                services.ConfigureOpenTelemetryLoggerProvider(logs =>
                    logs.AddProcessor(new SimpleLogRecordExportProcessor(new CapturingExporter(ExportedLogs))));
                services.AddSingleton(Probe);
                services.AddSingleton(Published);
                services.ConfigureWolverine(opts =>
                {
                    opts.Discovery.IncludeAssembly(typeof(IntegrationFixture).Assembly);
                    opts.ConfigureRabbitMq().BindExchange(exchange).ToQueue(ProbeQueue);
                    opts.ListenToRabbitQueue(ProbeQueue).Sequential();
                });
            });
        });
        _ = factory.Server;
    }

    public async ValueTask DisposeAsync()
    {
        busScope?.Dispose();
        Epic.Dispose();
        if (factory is not null)
        {
            try
            {
                await factory.DisposeAsync();
            }
            catch (OperationCanceledException)
            {
                // The host's in-flight export is cancelled by shutdown; the containers below are what must be freed.
            }
        }

        await Task.WhenAll(postgres.DisposeAsync().AsTask(), rabbitMq.DisposeAsync().AsTask());
    }

    public async Task<T> QueryAsync<T>(Func<EpicIntegrationDb, Task<T>> query)
    {
        await using var scope = App.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<EpicIntegrationDb>());
    }

    /// <summary>Polls until the probe consumer has seen an event of the given type for the patient.</summary>
    public async Task<T> WaitForPublishedAsync<T>(Guid patientId, CancellationToken cancellationToken)
        where T : IntegrationEvent
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (Published.OfType<T>().FirstOrDefault(e => e.PartitionKey == patientId.ToString()) is { } found)
            {
                return found;
            }

            await Task.Delay(100, cancellationToken);
        }

        throw new TimeoutException($"{typeof(T).Name} for {patientId} was not published within 30 seconds");
    }

    // IMessageBus is scoped; a scope kept for the fixture's lifetime gives tests one bus to publish from.
    private IServiceScope? busScope;

    public IMessageBus Bus() => (busScope ??= App.Services.CreateScope()).ServiceProvider.GetRequiredService<IMessageBus>();

    private string ConnectionString(string user, string password) =>
        new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()) { Username = user, Password = password }.ConnectionString;

    private sealed class CapturingExporter(ConcurrentQueue<string> sink) : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var record in batch)
            {
                var scopes = new List<string>();
                record.ForEachScope(
                    (scope, list) =>
                    {
                        foreach (var item in scope)
                        {
                            list.Add($"{item.Key}={item.Value}");
                        }
                    },
                    scopes);
                sink.Enqueue(string.Join(" | ", new[] { record.CategoryName, record.FormattedMessage, record.Body, record.Exception?.ToString() }
                    .Concat(record.Attributes?.Select(a => $"{a.Key}={a.Value}") ?? [])
                    .Concat(scopes)));
            }

            return ExportResult.Success;
        }
    }
}

/// <summary>A test-only event published through the service's own exchange and consumed back from a probe queue.</summary>
public sealed record ProbeEvent(Guid PatientId) : IntegrationEvent
{
    public override int Version => 1;

    public override string PartitionKey => PatientId.ToString();
}

public sealed class ProbeLedger
{
    private int delivered;
    private int applied;

    public int Delivered => Volatile.Read(ref delivered);

    public int Applied => Volatile.Read(ref applied);

    public void RecordDelivery() => Interlocked.Increment(ref delivered);

    public void RecordApplied() => Interlocked.Increment(ref applied);
}

public static class ProbeEventHandler
{
    public static async Task Handle(ProbeEvent message, EpicIntegrationDb db, ProbeLedger ledger, CancellationToken cancellationToken)
    {
        ledger.RecordDelivery();
        if (!await db.TryClaimAsync(message, nameof(ProbeEventHandler), cancellationToken))
        {
            return;
        }

        ledger.RecordApplied();
    }
}

public static class PublishedEventHandler
{
    public static void Handle(EpicSummarySynced message, ConcurrentQueue<IntegrationEvent> published) => published.Enqueue(message);

    public static void Handle(EpicPatientMerged message, ConcurrentQueue<IntegrationEvent> published) => published.Enqueue(message);
}
