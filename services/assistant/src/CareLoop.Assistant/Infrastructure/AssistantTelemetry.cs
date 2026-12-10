using System.Diagnostics;
using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Infrastructure;

/// <summary>
/// One span per retrieval stage and per model call, exported with the service's traces and, when a key is set, to
/// LangSmith. Attributes are names, counts and token totals only; prompt and completion text never become a tag.
/// </summary>
public static class AssistantTelemetry
{
    public const string SourceName = "CareLoop.Assistant";

    public static readonly ActivitySource Source = new(SourceName);

    public static Activity? StartStage(string stage) => Source.StartActivity($"retrieval {stage}")?.SetTag("careloop.stage", stage);

    public static void EndStage(Activity? activity, int hits, bool skipped) => activity?.SetTag("careloop.hits", hits).SetTag("careloop.skipped", skipped).Dispose();

    public static Activity? StartModelCall(CallRole role, string provider, string model) =>
        Source.StartActivity($"chat {role}".ToLowerInvariant())
            ?.SetTag("gen_ai.system", provider)
            .SetTag("gen_ai.operation.name", "chat")
            .SetTag("gen_ai.request.model", model)
            .SetTag("careloop.role", role.ToString().ToLowerInvariant());

    public static void EndModelCall(Activity? activity, ModelCall? call, string outcome) =>
        activity?.SetTag("gen_ai.usage.input_tokens", call?.InputTokens).SetTag("gen_ai.usage.output_tokens", call?.OutputTokens).SetTag("careloop.outcome", outcome).Dispose();
}
