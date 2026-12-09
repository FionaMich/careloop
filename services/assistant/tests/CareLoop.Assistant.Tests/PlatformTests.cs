using System.Net;
using CareLoop.Platform.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Wolverine;

namespace CareLoop.Assistant.Tests;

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
    public async Task EC_MSG_001_the_same_event_delivered_twice_is_applied_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var @event = new ProbeEvent(Guid.NewGuid());
        var before = (fixture.Probe.Delivered, fixture.Probe.Applied);
        await using var scope = fixture.App.Services.CreateAsyncScope();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();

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
