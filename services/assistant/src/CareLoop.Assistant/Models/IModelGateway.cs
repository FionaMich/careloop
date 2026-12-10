using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Models;

/// <summary>Everything the answer role needs. The gateway renders it; the scripted fake reads it as data.</summary>
public sealed record AnswerPrompt(string Question, IReadOnlyList<Source> Sources);

/// <summary>The answer split into sentences, each to be judged against the same sources.</summary>
public sealed record VerifyPrompt(IReadOnlyList<string> Sentences, IReadOnlyList<Source> Sources);

/// <summary>Corrective RAG step one: are these sources (the patient's records plus retrieved material) enough to answer?</summary>
public sealed record GradePrompt(string Question, IReadOnlyList<Source> Sources);

/// <summary>Corrective RAG step two: rephrase the question as a search for what the grader said was missing.</summary>
public sealed record RewritePrompt(string Question, string? Missing);

public sealed record Grade(bool Sufficient, string? Missing);

public sealed record ModelReply<T>(T Value, ModelCall Call);

/// <summary>Judgement per sentence, by index into <see cref="VerifyPrompt.Sentences"/>; a missing index counts as unsupported.</summary>
public sealed record Verdicts(IReadOnlyList<bool> Supported);

/// <summary>
/// The one door to every model. Production wires Claude through Anthropic's SDK; tests wire a scripted fake,
/// so no test ever reaches the network. Throws <see cref="ModelUnavailableException"/> when the provider cannot answer.
/// </summary>
public interface IModelGateway
{
    /// <summary>False when no key or <c>MODEL_PROVIDER=none</c>: the service runs, readiness says degraded, chat answers 503.</summary>
    bool IsConfigured { get; }

    Task<ModelReply<string>> AnswerAsync(AnswerPrompt prompt, CancellationToken cancellationToken);

    Task<ModelReply<Verdicts>> VerifyAsync(VerifyPrompt prompt, CancellationToken cancellationToken);

    Task<ModelReply<Grade>> GradeAsync(GradePrompt prompt, CancellationToken cancellationToken);

    Task<ModelReply<string>> RewriteAsync(RewritePrompt prompt, CancellationToken cancellationToken);
}

public sealed class ModelUnavailableException(string reason, Exception? inner = null) : Exception(reason, inner);

/// <summary>Wired when there is no key or the provider is switched off: the kill switch in the vendor register.</summary>
public sealed class UnavailableModelGateway : IModelGateway
{
    public bool IsConfigured => false;

    public Task<ModelReply<string>> AnswerAsync(AnswerPrompt prompt, CancellationToken cancellationToken) => throw Off();

    public Task<ModelReply<Verdicts>> VerifyAsync(VerifyPrompt prompt, CancellationToken cancellationToken) => throw Off();

    public Task<ModelReply<Grade>> GradeAsync(GradePrompt prompt, CancellationToken cancellationToken) => throw Off();

    public Task<ModelReply<string>> RewriteAsync(RewritePrompt prompt, CancellationToken cancellationToken) => throw Off();

    private static ModelUnavailableException Off() => new("No model provider is configured.");
}
