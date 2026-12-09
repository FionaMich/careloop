using System.Net;
using CareLoop.Platform.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Wolverine;
using static CareLoop.Readings.Tests.Api;
using CareLoop.Readings.Domain;
using CareLoop.Readings.Api;

namespace CareLoop.Readings.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class PlatformTests(IntegrationFixture fixture)
{
    [Fact]
    public async Task Reports_ready_when_its_database_and_broker_are_reachable()
    {
        using var client = fixture.App.CreateClient();

        var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Serves_its_OpenAPI_document()
    {
        using var client = fixture.App.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public void EC_GOV_001_a_canary_value_written_through_ILogger_never_reaches_the_log_sink()
    {
        var marker = Guid.NewGuid();
        var logger = fixture.App.Services.GetRequiredService<ILogger<PlatformTests>>();

        logger.LogInformation("Canary probe {Marker} for {Name} {Email} {Mrn}", marker, $"{Canary.GivenName} {Canary.FamilyName}", Canary.Email, Canary.Mrn);

        var exported = Assert.Single(fixture.ExportedLogs, line => line.Contains(marker.ToString()));
        Assert.Contains(PatientDataScrubber.Redacted, exported);
        Assert.All(Canary.Values, canary => Assert.DoesNotContain(canary, exported, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MSG_003_outbox_survives_broker_outage()
    {
        using var client = fixture.App.CreateClient();
        var patientId = Guid.NewGuid();
        await fixture.EnrolAsync(patientId, Programme.Hypertension, Tier.High);

        await fixture.SetBrokerRunningAsync(false);
        try
        {
            var response = await client.PostReadingAsync(BloodPressure(patientId, 182, 112));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.NotNull((await response.ReadRecordedAsync()).AlertId);
            Assert.Contains((await client.AlertsAsync(patientId)), a => a.Status == AlertStatus.Raised);
        }
        finally
        {
            await fixture.SetBrokerRunningAsync(true);
        }

        var raised = await WaitForAsync(() => fixture.Published.OfType<AlertRaised>().Where(e => e.PatientId == patientId).ToList(), l => l.Count >= 1, TimeSpan.FromSeconds(90));
        Assert.Single(raised);
    }

    private static async Task<T> WaitForAsync<T>(Func<T> read, Func<T, bool> done, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var value = read();
            if (done(value) || DateTime.UtcNow > deadline)
            {
                return value;
            }

            await Task.Delay(200, Ct);
        }
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MSG_001_the_same_event_delivered_twice_is_applied_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var @event = new ProbeEvent(Guid.NewGuid());
        var before = (fixture.Probe.Delivered, fixture.Probe.Applied);
        var bus = fixture.Bus();

        await bus.PublishAsync(@event);
        await bus.PublishAsync(@event);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (fixture.Probe.Delivered < before.Delivered + 2 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, ct);
        }

        Assert.Equal(before.Delivered + 2, fixture.Probe.Delivered);
        Assert.Equal(before.Applied + 1, fixture.Probe.Applied);

        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync(ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM processed_events WHERE event_id = @id", connection);
        count.Parameters.AddWithValue("id", @event.EventId);
        Assert.Equal(1L, await count.ExecuteScalarAsync(ct));
    }
}
