using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CareLoop.Assistant.Api;
using CareLoop.Assistant.Domain;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Assistant.Tests;

[Collection(IntegrationCollection.Name)]
public sealed class ConversationApiTests(IntegrationFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_patient_starts_a_conversation_asks_and_reads_it_back_with_citations()
    {
        var patientId = Guid.NewGuid();
        fixture.Patients.Patients[patientId] = Corpus.Ruth;
        using var client = fixture.ClientFor(patientId);

        var started = await client.PostAsync("/v1/conversations", null, Ct);
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var conversation = (await started.Content.ReadFromJsonAsync<ConversationView>(Json, Ct))!;

        var reply = await client.PostAsJsonAsync($"/v1/conversations/{conversation.Id}/messages", new { text = "how do I measure my blood pressure at home" }, Ct);
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        var message = (await reply.Content.ReadFromJsonAsync<MessageView>(Json, Ct))!;
        Assert.Equal(Outcome.Answered, message.Outcome);
        Assert.Contains("corpus: home-blood-pressure", message.Citations);

        var read = (await client.GetFromJsonAsync<ConversationView>($"/v1/conversations/{conversation.Id}", Json, Ct))!;
        Assert.Equal([MessageRole.Patient, MessageRole.Assistant], read.Messages.Select(m => m.Role));

        var events = await fixture.QueryAsync(db => db.AiEvents.Where(e => e.ConversationId == conversation.Id).OrderBy(e => e.Role).ToListAsync(Ct));
        Assert.Equal([CallRole.Answer, CallRole.Grade, CallRole.Verify], events.Select(e => e.Role));
        Assert.All(events, e => Assert.Equal("us", e.Region));
        Assert.All(events, e => Assert.True(e.InputTokens > 0));
        Assert.Contains("corpus: home-blood-pressure", events[0].Sources);
        Assert.All(events, e => Assert.Contains("\"keyword\"", e.RetrievalStages));
    }

    [Fact]
    public async Task Identity_comes_from_the_session_header_never_from_the_body_or_another_patients_id()
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        using var ownerClient = fixture.ClientFor(owner);
        using var otherClient = fixture.ClientFor(other);
        using var anonymous = fixture.App.CreateClient();
        var conversation = (await (await ownerClient.PostAsync("/v1/conversations", null, Ct)).Content.ReadFromJsonAsync<ConversationView>(Json, Ct))!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/v1/conversations", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/v1/conversations/{conversation.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync($"/v1/conversations/{conversation.Id}/messages", new { text = "hello", patientId = owner }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.DeleteAsync($"/v1/conversations/{conversation.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync($"/v1/conversations/{conversation.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_patient_clears_their_conversation_and_the_messages_go_with_it_but_the_audit_rows_stay()
    {
        var patientId = Guid.NewGuid();
        using var client = fixture.ClientFor(patientId);
        var conversation = (await (await client.PostAsync("/v1/conversations", null, Ct)).Content.ReadFromJsonAsync<ConversationView>(Json, Ct))!;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/v1/conversations/{conversation.Id}/messages", new { text = "what does the high tier mean" }, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/v1/conversations/{conversation.Id}", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/v1/conversations/{conversation.Id}", Ct)).StatusCode);
        Assert.Equal(0, await fixture.QueryAsync(db => db.Messages.CountAsync(m => m.ConversationId == conversation.Id, Ct)));
        Assert.Equal(3, await fixture.QueryAsync(db => db.AiEvents.CountAsync(e => e.ConversationId == conversation.Id, Ct)));
    }

    [Fact]
    public async Task An_empty_or_oversized_question_is_refused_with_400()
    {
        using var client = fixture.ClientFor(Guid.NewGuid());
        var conversation = (await (await client.PostAsync("/v1/conversations", null, Ct)).Content.ReadFromJsonAsync<ConversationView>(Json, Ct))!;

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/v1/conversations/{conversation.Id}/messages", new { text = "  " }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/v1/conversations/{conversation.Id}/messages", new { text = new string('a', AssistantApi.MaxQuestionLength + 1) }, Ct)).StatusCode);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_AI_004_provider_down_returns_503_records_the_attempt_and_logs_no_message_text()
    {
        var patientId = Guid.NewGuid();
        using var client = fixture.ClientFor(patientId);
        var conversation = (await (await client.PostAsync("/v1/conversations", null, Ct)).Content.ReadFromJsonAsync<ConversationView>(Json, Ct))!;
        var secret = $"my-unique-question-{Guid.NewGuid():N}";
        var logsBefore = fixture.ExportedLogs.Count;

        fixture.Model.Down = true;
        try
        {
            var response = await client.PostAsJsonAsync($"/v1/conversations/{conversation.Id}/messages", new { text = $"what does the high tier mean {secret}" }, Ct);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("assistant unavailable", problem.GetProperty("title").GetString());
        }
        finally
        {
            fixture.Model.Down = false;
        }

        var events = await fixture.QueryAsync(db => db.AiEvents.Where(e => e.ConversationId == conversation.Id).ToListAsync(Ct));
        Assert.Equal(Outcome.Unavailable, Assert.Single(events).Outcome);
        var lines = fixture.ExportedLogs.Skip(logsBefore).ToList();
        Assert.Contains(lines, l => l.Contains("unavailable", StringComparison.OrdinalIgnoreCase));
        Assert.All(lines, l => Assert.DoesNotContain(secret, l));
    }
}
