using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Retrieval;

/// <summary>One ranked piece of approved material from one stage; the pipeline fuses hits across stages.</summary>
public sealed record Hit(Source Source, string Stage, double Score);

/// <summary>What one stage did on one pass: counts and timing only, never text.</summary>
public sealed record StageTrace(string Stage, int Hits, long Milliseconds, bool Skipped = false);

/// <summary>
/// The pipeline's result. <see cref="Sufficient"/> false means the grader judged the sources too thin even after a
/// rewrite, so the engine hands over instead of answering. <see cref="Calls"/> carries the grade and rewrite calls to ai_events.
/// </summary>
public sealed record Retrieval(IReadOnlyList<Source> Sources, IReadOnlyList<StageTrace> Stages, bool Sufficient, string? RewrittenQuestion)
{
    public IReadOnlyList<ModelCall> Calls { get; init; } = [];
}

public static class Stages
{
    public const string Keyword = "keyword";
    public const string Vector = "vector";
    public const string Fusion = "fusion";
    public const string Graph = "graph";
    public const string Grade = "grade";
    public const string Rewrite = "rewrite";

    /// <summary>The search stages every trace reports, present or skipped.</summary>
    public static readonly string[] Search = [Keyword, Vector, Graph];
}

public interface IRetriever
{
    Task<Retrieval> RetrieveAsync(string question, PatientContext patient, int limit, CancellationToken ct);
}

/// <summary>One way of finding material: keyword, vector or graph. Throwing marks the stage skipped for that pass.</summary>
public interface ISearchStage
{
    string Name { get; }

    Task<IReadOnlyList<Hit>> SearchAsync(string question, PatientContext patient, int limit, CancellationToken ct);
}

public interface IEmbedder
{
    string Model { get; }

    int Dimension { get; }

    bool IsConfigured { get; }

    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct);
}

public interface IKnowledgeGraph
{
    bool IsConfigured { get; }

    Task<IReadOnlyList<GraphPath>> ExpandAsync(IReadOnlyList<string> anchors, int limit, CancellationToken ct);
}

/// <summary>A one- or two-hop path from an anchor node to a corpus section; <see cref="Relationship"/> joins the hop types with <c>-></c>.</summary>
public sealed record GraphPath(string From, string Relationship, string SectionSlug, string SectionTitle, string Text);
