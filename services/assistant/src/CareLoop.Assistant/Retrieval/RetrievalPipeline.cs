using System.Diagnostics;
using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Infrastructure;
using CareLoop.Assistant.Models;
using CareLoop.Platform.Logging;
using Microsoft.Extensions.Logging;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// The ordered table of search stages plus the grader. Each pass runs every stage, fuses the hit lists by reciprocal
/// rank and keeps the top <c>limit</c>. With correction on, the grader judges the sources; an insufficient set gets one
/// rewritten query and a second pass, and a second insufficient grade tells the engine to hand over. A stage that is not
/// registered, or that throws, is reported skipped so the trace shows what ran.
/// </summary>
public sealed class RetrievalPipeline(IEnumerable<ISearchStage> stages, IModelGateway gateway, CorrectiveOptions corrective, ILogger<RetrievalPipeline> logger) : IRetriever
{
    private const int RrfK = 60;

    private readonly IReadOnlyList<ISearchStage> stages = stages.ToList();

    public async Task<Retrieval> RetrieveAsync(string question, PatientContext patient, int limit, CancellationToken ct)
    {
        var (sources, traces) = await PassAsync(question, patient, limit, ct);
        if (!corrective.Enabled)
        {
            return new Retrieval(sources, traces, Sufficient: true, RewrittenQuestion: null);
        }

        // The patient's records count as evidence for the grader, screened the same way the engine screens them.
        var screen = new PatientDataScrubber(patient.Identifiers);
        var records = patient.ToSources().Select(s => new Source(s.Tag, screen.Scrub(InjectionFilter.Strip(s.Text))!)).ToList();
        var calls = new List<ModelCall>();
        var grade = await GradeAsync(question, records, sources, traces, calls, ct);
        if (grade.Sufficient)
        {
            return new Retrieval(sources, traces, true, null) { Calls = calls };
        }

        var watch = Stopwatch.StartNew();
        var span = AssistantTelemetry.StartStage(Stages.Rewrite);
        var rewrite = await gateway.RewriteAsync(new RewritePrompt(question, grade.Missing), ct);
        calls.Add(rewrite.Call);
        var rewritten = string.IsNullOrWhiteSpace(rewrite.Value) ? null : screen.Scrub(rewrite.Value.Trim());
        traces.Add(new StageTrace(Stages.Rewrite, rewritten is null ? 0 : 1, watch.ElapsedMilliseconds));
        AssistantTelemetry.EndStage(span, rewritten is null ? 0 : 1, skipped: false);
        if (rewritten is null)
        {
            return new Retrieval(sources, traces, false, null) { Calls = calls };
        }

        var (second, secondTraces) = await PassAsync(rewritten, patient, limit, ct);
        traces.AddRange(secondTraces);
        var again = await GradeAsync(rewritten, records, second, traces, calls, ct);
        return new Retrieval(second.Count > 0 ? second : sources, traces, again.Sufficient, rewritten) { Calls = calls };
    }

    private async Task<Grade> GradeAsync(string question, IReadOnlyList<Source> records, IReadOnlyList<Source> sources, List<StageTrace> traces, List<ModelCall> calls, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        var span = AssistantTelemetry.StartStage(Stages.Grade);
        var reply = await gateway.GradeAsync(new GradePrompt(question, [.. records, .. sources]), ct);
        calls.Add(reply.Call);
        traces.Add(new StageTrace(Stages.Grade, reply.Value.Sufficient ? sources.Count : 0, watch.ElapsedMilliseconds));
        AssistantTelemetry.EndStage(span, reply.Value.Sufficient ? sources.Count : 0, skipped: false);
        return reply.Value;
    }

    private async Task<(IReadOnlyList<Source> Sources, List<StageTrace> Traces)> PassAsync(string question, PatientContext patient, int limit, CancellationToken ct)
    {
        var traces = new List<StageTrace>();
        var lists = new List<IReadOnlyList<Hit>>();
        foreach (var name in Stages.Search)
        {
            if (stages.FirstOrDefault(s => s.Name == name) is not { } stage)
            {
                traces.Add(new StageTrace(name, 0, 0, Skipped: true));
                continue;
            }

            var watch = Stopwatch.StartNew();
            var span = AssistantTelemetry.StartStage(name);
            try
            {
                var hits = await stage.SearchAsync(question, patient, limit, ct);
                lists.Add(hits);
                traces.Add(new StageTrace(name, hits.Count, watch.ElapsedMilliseconds));
                AssistantTelemetry.EndStage(span, hits.Count, skipped: false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The type names the failure (timeout, auth, connection); the message could echo the question, so it stays out.
                logger.LogWarning("Retrieval stage {Stage} skipped: {Reason}", name, e.GetType().Name);
                traces.Add(new StageTrace(name, 0, watch.ElapsedMilliseconds, Skipped: true));
                AssistantTelemetry.EndStage(span, 0, skipped: true);
            }
        }

        // On a tied RRF score the graph wins: a section linked to the patient's own medicine or programme outranks an equal-rank word match.
        var fused = Fuse(lists.OrderBy(l => l.Count == 0 || l[0].Stage == Stages.Graph ? 0 : 1).ToList(), limit);
        traces.Add(new StageTrace(Stages.Fusion, fused.Count, 0));
        AssistantTelemetry.EndStage(AssistantTelemetry.StartStage(Stages.Fusion), fused.Count, skipped: false);
        return (fused, traces);
    }

    /// <summary>Reciprocal rank fusion: a source found by several stages outranks one found high by a single stage.</summary>
    public static IReadOnlyList<Source> Fuse(IReadOnlyList<IReadOnlyList<Hit>> lists, int limit)
    {
        var scores = new Dictionary<Source, (double Score, int Order)>();
        foreach (var list in lists)
        {
            for (var rank = 0; rank < list.Count; rank++)
            {
                var source = list[rank].Source;
                var current = scores.GetValueOrDefault(source, (0, scores.Count));
                scores[source] = (current.Score + (1.0 / (RrfK + rank + 1)), current.Order);
            }
        }

        return scores.OrderByDescending(s => s.Value.Score).ThenBy(s => s.Value.Order).Take(limit).Select(s => s.Key).ToList();
    }
}
