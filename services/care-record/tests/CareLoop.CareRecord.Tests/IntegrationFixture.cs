using System.Collections.Concurrent;
using System.Diagnostics;
using CareLoop.Platform.Messaging;
using CareLoop.CareRecord.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using DotNet.Testcontainers.Builders;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Wolverine;
using Wolverine.RabbitMQ;

namespace CareLoop.CareRecord.Tests;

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

    public const string Database = "care_record";
    public const string ProbeQueue = "care-record.probe";
    private const string AppPassword = "app-test";
    private const string MigratorPassword = "migrator-test";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:17")
        .WithDatabase(Database)
        // Test data is thrown away, so it lives in memory: no disk syncs, much faster on a laptop disk.
        .WithTmpfsMount("/var/lib/postgresql/data")
        .WithReuse(true)
        .Build();

    private readonly RabbitMqContainer rabbitMq = new RabbitMqBuilder("rabbitmq:4-management").WithTmpfsMount("/var/lib/rabbitmq").WithLabel("careloop.service", "care-record").WithReuse(true).Build();

    private WebApplicationFactory<Program>? factory;

    /// <summary>Every log record the service exported, flattened to text: message, attributes, scopes and exception.</summary>
    public ConcurrentQueue<string> ExportedLogs { get; } = new();

    public ProbeLedger Probe { get; } = new();

    /// <summary>Every span the service exported, flattened to text: name, tags and events.</summary>
    public ConcurrentQueue<string> ExportedSpans { get; } = new();

    public string RabbitMqUri => rabbitMq.GetConnectionString();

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

        var exchange = "careloop.care-record";
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting("ConnectionStrings:Database", AppConnectionString);
            web.UseSetting("ConnectionStrings:Migrations", ConnectionString($"{Database}_migrator", MigratorPassword));
            web.UseSetting("RabbitMq:Uri", rabbitMq.GetConnectionString());
            web.UseSetting("MigrateOnStartup", "true");
            web.ConfigureServices(services =>
            {
                services.ConfigureOpenTelemetryLoggerProvider(logs =>
                    logs.AddProcessor(new SimpleLogRecordExportProcessor(new CapturingExporter(ExportedLogs))));
                services.ConfigureOpenTelemetryTracerProvider(traces =>
                    traces.AddProcessor(new SimpleActivityExportProcessor(new CapturingSpanExporter(ExportedSpans))));
                services.AddSingleton(Probe);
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
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }

        await Task.WhenAll(postgres.DisposeAsync().AsTask(), rabbitMq.DisposeAsync().AsTask());
    }

    private string ConnectionString(string user, string password) =>
        new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()) { Username = user, Password = password }.ConnectionString;

    private sealed class CapturingSpanExporter(ConcurrentQueue<string> sink) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var span in batch)
            {
                sink.Enqueue(string.Join(" | ", new[] { span.DisplayName }
                    .Concat(span.TagObjects.Select(t => $"{t.Key}={t.Value}"))
                    .Concat(span.Events.Select(e => e.Name + " " + string.Join(",", e.Tags.Select(t => $"{t.Key}={t.Value}"))))));
            }

            return ExportResult.Success;
        }
    }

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
    public static async Task Handle(ProbeEvent message, CareRecordDb db, ProbeLedger ledger, CancellationToken cancellationToken)
    {
        ledger.RecordDelivery();
        if (!await db.TryClaimAsync(message, nameof(ProbeEventHandler), cancellationToken))
        {
            return;
        }

        ledger.RecordApplied();
    }
}
