using System.Diagnostics;
using CareLoop.Assistant.Domain;
using Microsoft.Extensions.Logging;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// The ordered table of search stages. Each pass runs every stage, fuses the hit lists by reciprocal rank and keeps the
/// top <c>limit</c>. A stage that is not registered, or that throws, is reported skipped so the trace shows what ran.
/// </summary>
public sealed class RetrievalPipeline(IEnumerable<ISearchStage> stages, ILogger<RetrievalPipeline> logger) : IRetriever
{
    private const int RrfK = 60;

    private readonly IReadOnlyList<ISearchStage> stages = stages.ToList();

    public async Task<Retrieval> RetrieveAsync(string question, PatientContext patient, int limit, CancellationToken ct)
    {
        var (sources, traces) = await PassAsync(question, patient, limit, ct);
        return new Retrieval(sources, traces, Sufficient: true, RewrittenQuestion: null);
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
            try
            {
                var hits = await stage.SearchAsync(question, patient, limit, ct);
                lists.Add(hits);
                traces.Add(new StageTrace(name, hits.Count, watch.ElapsedMilliseconds));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The type names the failure (timeout, auth, connection); the message could echo the question, so it stays out.
                logger.LogWarning("Retrieval stage {Stage} skipped: {Reason}", name, e.GetType().Name);
                traces.Add(new StageTrace(name, 0, watch.ElapsedMilliseconds, Skipped: true));
            }
        }

        var fused = Fuse(lists, limit);
        traces.Add(new StageTrace(Stages.Fusion, fused.Count, 0));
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
