namespace CareLoop.Assistant.Domain;

public sealed class Conversation
{
    private Conversation()
    {
    }

    public Guid Id { get; private set; }

    public Guid PatientId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public static Conversation Start(Guid patientId, DateTimeOffset now) => new() { Id = Guid.CreateVersion7(), PatientId = patientId, StartedAt = now.ToUniversalTime() };
}

public sealed class Message
{
    private Message()
    {
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    public Guid PatientId { get; private set; }

    public MessageRole Role { get; private set; }

    public string Text { get; private set; } = "";

    public Outcome? Outcome { get; private set; }

    public List<string> Citations { get; private set; } = [];

    public DateTimeOffset SentAt { get; private set; }

    public static Message From(Conversation c, MessageRole role, string text, Outcome? outcome, IEnumerable<string> citations, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), ConversationId = c.Id, PatientId = c.PatientId, Role = role, Text = text, Outcome = outcome, Citations = citations.ToList(), SentAt = now.ToUniversalTime(),
    };
}

/// <summary>The audit row for one model call or gate decision. Numbers, names and ids only: never message text.</summary>
public sealed class AiEvent
{
    private AiEvent()
    {
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    public Guid PatientId { get; private set; }

    public CallRole Role { get; private set; }

    public string Model { get; private set; } = "";

    public string Provider { get; private set; } = "";

    public string Region { get; private set; } = "";

    public int InputTokens { get; private set; }

    public int OutputTokens { get; private set; }

    public int LatencyMs { get; private set; }

    public Outcome Outcome { get; private set; }

    public List<string> Sources { get; private set; } = [];

    /// <summary>JSON array of the retrieval stage traces (stage, hits, milliseconds, skipped); null for a gate decision.</summary>
    public string? RetrievalStages { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static AiEvent Record(Guid conversationId, Guid patientId, ModelCall call, Outcome outcome, IEnumerable<string> sources, string? retrievalStages, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), ConversationId = conversationId, PatientId = patientId, Role = call.Role, Model = call.Model, Provider = call.Provider, Region = call.Region,
        InputTokens = call.InputTokens, OutputTokens = call.OutputTokens, LatencyMs = call.LatencyMs, Outcome = outcome, Sources = sources.ToList(), RetrievalStages = retrievalStages, OccurredAt = now.ToUniversalTime(),
    };
}

/// <summary>What one call cost, for ai_events. A gate decision is a call with no model and zero tokens.</summary>
public sealed record ModelCall(CallRole Role, string Model, string Provider, string Region, int InputTokens, int OutputTokens, int LatencyMs)
{
    public static readonly ModelCall Gate = new(CallRole.Gate, "", "none", "", 0, 0, 0);
}
