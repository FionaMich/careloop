using System.Collections.Concurrent;
using System.Diagnostics;
using CareLoop.Assistant.Infrastructure;
using CareLoop.Assistant.Retrieval;

namespace CareLoop.Assistant.Tests;

public sealed class TracingTests
{
    [Fact]
    public async Task A_turn_emits_one_span_per_stage_with_counts_and_never_the_question_text()
    {
        // Spans from tests running in parallel stop on other threads; a List can drop items under concurrent Add.
        var all = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AssistantTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = all.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var secret = $"unique-{Guid.NewGuid():N}";
        // Other test classes run at the same time; only spans under this test's root belong to this turn.
        using var root = new Activity("test turn").Start();

        await Corpus.Engine(new ScriptedModelGateway()).AnswerAsync($"why do I weigh myself every day {secret}", Corpus.Ruth, TestContext.Current.CancellationToken);
        var spans = all.Where(s => s.RootId == root.RootId).ToList();

        Assert.Equal(
            [Stages.Keyword, Stages.Vector, Stages.Graph, Stages.Fusion, Stages.Grade],
            spans.Select(s => s.GetTagItem("careloop.stage")).Cast<string>());
        var keyword = spans.Single(s => Equals(s.GetTagItem("careloop.stage"), Stages.Keyword));
        Assert.Equal("retrieval keyword", keyword.DisplayName);
        Assert.True((int)keyword.GetTagItem("careloop.hits")! > 0);
        Assert.Equal(false, keyword.GetTagItem("careloop.skipped"));
        Assert.All(spans, s => Assert.DoesNotContain(secret, string.Join(" ", s.TagObjects.Select(t => $"{t.Key}={t.Value}")) + s.DisplayName));
    }
}
