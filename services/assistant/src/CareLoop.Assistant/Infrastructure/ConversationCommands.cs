using System.Text.Json;
using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Models;
using CareLoop.Platform.Logging;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Assistant.Infrastructure;

/// <summary>Persists what the engine decides. Every query is scoped to the session patient; another patient's conversation is simply not found.</summary>
public sealed class ConversationCommands(AssistantDb db, AnswerEngine engine, IPatientContextSource patients, TimeProvider clock, ILogger<ConversationCommands> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Conversation> StartAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var conversation = Conversation.Start(patientId, clock.GetUtcNow());
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return conversation;
    }

    public Task<Conversation?> FindAsync(Guid patientId, Guid conversationId, CancellationToken cancellationToken) =>
        db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == conversationId && c.PatientId == patientId, cancellationToken);

    public Task<List<Message>> MessagesAsync(Guid patientId, Guid conversationId, CancellationToken cancellationToken) =>
        db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId && m.PatientId == patientId).OrderBy(m => m.SentAt).ThenBy(m => m.Id).ToListAsync(cancellationToken);

    /// <summary>Returns null when the conversation is not this patient's. Throws <see cref="ModelUnavailableException"/> after recording the attempt.</summary>
    public async Task<Message?> AskAsync(Guid patientId, Guid conversationId, string text, CancellationToken cancellationToken)
    {
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == conversationId && c.PatientId == patientId, cancellationToken);
        if (conversation is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        db.Messages.Add(Message.From(conversation, MessageRole.Patient, text, null, [], now));
        var patient = await patients.LoadAsync(patientId, cancellationToken);

        Turn turn;
        try
        {
            turn = await engine.AnswerAsync(text, patient, cancellationToken);
        }
        catch (ModelUnavailableException)
        {
            db.AiEvents.Add(AiEvent.Record(conversation.Id, patientId, new ModelCall(CallRole.Answer, "", AnthropicModelGateway.Provider, "", 0, 0, 0), Outcome.Unavailable, [], null, now));
            await db.SaveChangesAsync(cancellationToken);
            using (logger.BeginPatientScope(patientId))
            {
                logger.LogWarning("Model provider unavailable for conversation {ConversationId}", conversation.Id);
            }

            throw;
        }

        var reply = Message.From(conversation, MessageRole.Assistant, turn.Answer, turn.Outcome, turn.Citations, now);
        db.Messages.Add(reply);
        var stages = turn.Retrieval is { } retrieval ? JsonSerializer.Serialize(retrieval.Stages, Json) : null;
        db.AiEvents.AddRange(turn.Calls.Select(call => AiEvent.Record(conversation.Id, patientId, call, turn.Outcome, turn.Sources, stages, now)));
        await db.SaveChangesAsync(cancellationToken);
        return reply;
    }

    /// <summary>The patient clears their own conversation: messages go with it; ai_events stay, they hold no text.</summary>
    public async Task<bool> ClearAsync(Guid patientId, Guid conversationId, CancellationToken cancellationToken) =>
        await db.Conversations.Where(c => c.Id == conversationId && c.PatientId == patientId).ExecuteDeleteAsync(cancellationToken) > 0;
}
