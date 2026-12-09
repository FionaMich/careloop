using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Contracts;
using CareLoop.Platform.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace CareLoop.CareCoordination.Tests;

/// <summary>Sends events to the service's real inbox queue and reads results back through its HTTP API.</summary>
internal sealed class Harness(IntegrationFixture fixture)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly Uri Inbox = new($"rabbitmq://queue/{Inboxes.Queue}");

    public static string NewProgramme() => $"programme-{Guid.NewGuid():N}";

    public Task SendAsync(params IntegrationEvent[] events) => SendAsync(events.AsEnumerable());

    public async Task SendAsync(IEnumerable<IntegrationEvent> events)
    {
        var endpoint = fixture.App.Services.GetRequiredService<IMessageBus>().EndpointFor(Inbox);
        foreach (var @event in events)
        {
            await endpoint.SendAsync(@event);
        }
    }

    public HttpClient Client() => fixture.App.CreateClient();

    public async Task<IReadOnlyList<CaseView>> WorklistAsync(string query)
    {
        using var client = Client();
        return await client.GetFromJsonAsync<List<CaseView>>($"/v1/worklist?{query}", Json, TestContext.Current.CancellationToken) ?? [];
    }

    public static async Task<T> EventuallyAsync<T>(Func<Task<T>> get, Func<T, bool> done, string because)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var value = await get();
            if (done(value))
            {
                return value;
            }

            Assert.True(DateTime.UtcNow < deadline, $"Timed out waiting for: {because}");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    public async Task<CaseView> CaseForAsync(string programme, Guid patientId, Func<CaseView, bool> done, string because) =>
        (await EventuallyAsync(
            async () => (await WorklistAsync($"programme={programme}&state=Open&state=InProgress&state=Closed")).SingleOrDefault(c => c.PatientId == patientId),
            c => c is not null && done(c),
            because))!;
}

/// <summary>Records the events the service publishes, which arrive on the fixture's probe queue.</summary>
public static class CaseEventsHandler
{
    public static readonly ConcurrentQueue<IntegrationEvent> Seen = new();

    public static void Handle(CaseOpened message) => Seen.Enqueue(message);

    public static void Handle(CaseClosed message) => Seen.Enqueue(message);
}

/// <summary>Named personas shared by the tests and, later, the demo seed.</summary>
public static class Personas
{
    public static readonly Guid Daniel = new("d0000000-0000-0000-0000-000000000001");
    public static readonly Guid Ruth = new("d0000000-0000-0000-0000-000000000002");
    public static readonly Guid Amina = new("d0000000-0000-0000-0000-000000000003");

    /// <summary>Daniel: hypertension, High tier, a blood pressure alert. Ruth: heart failure, Medium tier, a weight alert. Amina: diabetes, Low tier, a glucose alert.</summary>
    public static IEnumerable<IntegrationEvent> Events(string programmeSuffix, DateTimeOffset now) =>
    [
        new PatientEnrolled(Amina, $"diabetes-{programmeSuffix}", "Low", now),
        new AlertRaised(Guid.NewGuid(), Amina, "Glucose", Guid.NewGuid(), Guid.NewGuid()),
        new PatientEnrolled(Ruth, $"heart-failure-{programmeSuffix}", "Medium", now),
        new AlertRaised(Guid.NewGuid(), Ruth, "Weight", Guid.NewGuid(), Guid.NewGuid()),
        new PatientEnrolled(Daniel, $"hypertension-{programmeSuffix}", "High", now),
        new AlertRaised(Guid.NewGuid(), Daniel, "BloodPressure", Guid.NewGuid(), Guid.NewGuid()),
    ];
}
