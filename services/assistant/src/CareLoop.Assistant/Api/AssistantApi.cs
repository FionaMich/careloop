using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Infrastructure;
using CareLoop.Assistant.Models;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CareLoop.Assistant.Api;

public sealed record SendMessageRequest(string? Text);

public sealed record MessageView(Guid Id, MessageRole Role, string Text, Outcome? Outcome, IReadOnlyList<string> Citations, DateTimeOffset SentAt)
{
    public static MessageView From(Message m) => new(m.Id, m.Role, m.Text, m.Outcome, m.Citations, m.SentAt);
}

public sealed record ConversationView(Guid Id, DateTimeOffset StartedAt, IReadOnlyList<MessageView> Messages);

public static class AssistantApi
{
    /// <summary>Set by the gateway from the verified session. The body never names a patient; the header is the only identity.</summary>
    public const string PatientHeader = "X-CareLoop-Patient-Id";

    public const int MaxQuestionLength = 2000;

    public static RouteGroupBuilder MapAssistantApi(this RouteGroupBuilder v1)
    {
        var conversations = v1.MapGroup("/conversations").AddEndpointFilter(RequirePatient);
        conversations.MapPost("/", StartAsync);
        conversations.MapGet("/{id:guid}", GetAsync);
        conversations.MapPost("/{id:guid}/messages", SendAsync);
        conversations.MapDelete("/{id:guid}", ClearAsync);
        return v1;
    }

    private static Guid PatientOf(HttpContext context) => Guid.Parse(context.Request.Headers[PatientHeader]!);

    private static ValueTask<object?> RequirePatient(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        Guid.TryParse(context.HttpContext.Request.Headers[PatientHeader], out var id) && id != Guid.Empty
            ? next(context)
            : ValueTask.FromResult<object?>(TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "No patient session", detail: $"The gateway must forward the verified patient id in {PatientHeader}."));

    private static async Task<Created<ConversationView>> StartAsync(HttpContext context, ConversationCommands commands, CancellationToken ct)
    {
        var conversation = await commands.StartAsync(PatientOf(context), ct);
        return TypedResults.Created($"/v1/conversations/{conversation.Id}", new ConversationView(conversation.Id, conversation.StartedAt, []));
    }

    private static async Task<Results<Ok<ConversationView>, NotFound>> GetAsync(Guid id, HttpContext context, ConversationCommands commands, CancellationToken ct)
    {
        var patientId = PatientOf(context);
        if (await commands.FindAsync(patientId, id, ct) is not { } conversation)
        {
            return TypedResults.NotFound();
        }

        var messages = await commands.MessagesAsync(patientId, id, ct);
        return TypedResults.Ok(new ConversationView(conversation.Id, conversation.StartedAt, messages.Select(MessageView.From).ToList()));
    }

    private static async Task<Results<Ok<MessageView>, NotFound, ValidationProblem, ProblemHttpResult>> SendAsync(
        Guid id, SendMessageRequest request, HttpContext context, ConversationCommands commands, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > MaxQuestionLength)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["text"] = [$"Required, at most {MaxQuestionLength} characters."] });
        }

        try
        {
            return await commands.AskAsync(PatientOf(context), id, request.Text.Trim(), ct) is { } reply ? TypedResults.Ok(MessageView.From(reply)) : TypedResults.NotFound();
        }
        catch (ModelUnavailableException)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "assistant unavailable", detail: "The assistant cannot answer right now. Your care team can help.");
        }
    }

    private static async Task<Results<NoContent, NotFound>> ClearAsync(Guid id, HttpContext context, ConversationCommands commands, CancellationToken ct) =>
        await commands.ClearAsync(PatientOf(context), id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
}
