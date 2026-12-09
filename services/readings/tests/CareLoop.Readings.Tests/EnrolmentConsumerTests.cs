using System.Text;
using CareLoop.Platform.Messaging;
using CareLoop.Readings.Api;
using CareLoop.Readings.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Wolverine;
using static CareLoop.Readings.Tests.Api;

namespace CareLoop.Readings.Tests;

/// <summary>Sends enrolments the way care-record does: to its exchange, consumed from readings' own queue.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class EnrolmentConsumerTests(IntegrationFixture fixture)
{
    private static readonly Uri CareRecordExchange = new($"rabbitmq://exchange/{Subscriptions.CareRecordExchange}");

    private Task SendAsCareRecordAsync(PatientEnrolled message) =>
        fixture.App.Services.GetRequiredService<IMessageBus>().EndpointFor(CareRecordExchange).SendAsync(message).AsTask();

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MSG_001_duplicate_event_is_applied_once()
    {
        var patientId = Guid.NewGuid();
        var enrolled = new PatientEnrolled(patientId, Guid.NewGuid(), Programme.Hypertension, Tier.Low);
        var sentinel = new PatientEnrolled(Guid.NewGuid(), Guid.NewGuid(), Programme.Diabetes, Tier.Low);

        await SendAsCareRecordAsync(enrolled);
        await SendAsCareRecordAsync(enrolled);
        await SendAsCareRecordAsync(sentinel);
        await fixture.WaitUntilProcessedAsync(sentinel.EventId, Ct);

        Assert.Equal(1, await fixture.QueryAsync(db => db.Set<ProcessedEvent>().CountAsync(p => p.EventId == enrolled.EventId, Ct)));
        var enrolment = Assert.Single(await fixture.QueryAsync(db => db.Enrolments.Where(e => e.PatientId == patientId).ToListAsync(Ct)));
        Assert.Equal((Programme.Hypertension, Tier.Low, enrolled.EnrolmentId), (enrolment.Programme, enrolment.Tier, enrolment.EnrolmentId));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_MSG_002_older_event_version_is_ignored()
    {
        var patientId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var newer = new PatientEnrolled(patientId, Guid.NewGuid(), Programme.HeartFailure, Tier.High) { OccurredAt = now };
        var older = new PatientEnrolled(patientId, Guid.NewGuid(), Programme.HeartFailure, Tier.Low) { OccurredAt = now.AddMinutes(-10) };

        await SendAsCareRecordAsync(newer);
        await SendAsCareRecordAsync(older);
        await fixture.WaitUntilProcessedAsync(older.EventId, Ct);

        var enrolment = Assert.Single(await fixture.QueryAsync(db => db.Enrolments.Where(e => e.PatientId == patientId).ToListAsync(Ct)));
        Assert.Equal((Tier.High, newer.EnrolmentId), (enrolment.Tier, enrolment.EnrolmentId));
    }

    [Fact]
    public async Task Care_record_events_readings_does_not_handle_are_discarded_without_blocking_the_queue()
    {
        var factory = new ConnectionFactory { Uri = new Uri(fixture.RabbitMqUri) };
        await using (var connection = await factory.CreateConnectionAsync(Ct))
        await using (var channel = await connection.CreateChannelAsync(cancellationToken: Ct))
        {
            var props = new BasicProperties { Type = "MedicinePrescribed.v1", ContentType = "application/json", MessageId = Guid.NewGuid().ToString() };
            var body = Encoding.UTF8.GetBytes($$"""{"patientId":"{{Guid.NewGuid()}}","medicineId":"{{Guid.NewGuid()}}","highRisk":true}""");
            await channel.BasicPublishAsync(Subscriptions.CareRecordExchange, "", mandatory: false, props, body, Ct);
        }

        var sentinel = new PatientEnrolled(Guid.NewGuid(), Guid.NewGuid(), Programme.Diabetes, Tier.Low);
        await SendAsCareRecordAsync(sentinel);
        await fixture.WaitUntilProcessedAsync(sentinel.EventId, Ct);
    }
}
