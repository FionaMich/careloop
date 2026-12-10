using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Retrieval;
using Microsoft.Extensions.Logging.Abstractions;

namespace CareLoop.Assistant.Tests;

public sealed class RetrievalPipelineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RetrievalPipeline Pipeline(params ISearchStage[] stages) => Pipeline(new ScriptedModelGateway(), stages);

    private static RetrievalPipeline Pipeline(ScriptedModelGateway model, params ISearchStage[] stages) => new(stages, model, new CorrectiveOptions(), NullLogger<RetrievalPipeline>.Instance);

    [Fact]
    public async Task An_insufficient_grade_rewrites_the_question_and_runs_the_stages_again()
    {
        var model = new ScriptedModelGateway();
        model.ScriptedGrades.Enqueue(false);
        model.ScriptedGrades.Enqueue(true);

        var retrieval = await Pipeline(model, Corpus.Retriever).RetrieveAsync("how do I weigh myself in the morning", Corpus.Ruth, 3, Ct);

        Assert.True(retrieval.Sufficient);
        Assert.Equal("weigh myself morn guidance", retrieval.RewrittenQuestion);
        Assert.Equal([CallRole.Grade, CallRole.Rewrite, CallRole.Grade], retrieval.Calls.Select(c => c.Role));
        Assert.Equal(2, retrieval.Stages.Count(s => s.Stage == Stages.Keyword));
        Assert.Equal("weigh", Assert.Single(model.RewritePrompts).Missing);
        Assert.Contains("care plan", model.GradePrompts.First().Sources.Select(s => s.Tag));
    }

    [Fact]
    public async Task Two_insufficient_grades_report_the_retrieval_as_insufficient_with_the_best_sources_so_far()
    {
        var model = new ScriptedModelGateway();

        var retrieval = await Pipeline(model, Corpus.Retriever).RetrieveAsync("what is the capital of France", Corpus.Ruth, 3, Ct);

        Assert.False(retrieval.Sufficient);
        Assert.Equal("capital france guidance", retrieval.RewrittenQuestion);
        Assert.Equal([CallRole.Grade, CallRole.Rewrite, CallRole.Grade], retrieval.Calls.Select(c => c.Role));
    }

    [Fact]
    public async Task With_correction_off_nothing_is_graded()
    {
        var model = new ScriptedModelGateway();
        var pipeline = new RetrievalPipeline([Corpus.Retriever], model, new CorrectiveOptions { Enabled = false }, NullLogger<RetrievalPipeline>.Instance);

        var retrieval = await pipeline.RetrieveAsync("what is the capital of France", Corpus.Ruth, 3, Ct);

        Assert.True(retrieval.Sufficient);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public void Fusion_ranks_a_source_found_by_two_stages_above_one_found_first_by_a_single_stage()
    {
        var onlyKeyword = new Source("corpus: a", "a");
        var both = new Source("corpus: b", "b");
        var keyword = new[] { new Hit(onlyKeyword, Stages.Keyword, 2), new Hit(both, Stages.Keyword, 1) };
        var vector = new[] { new Hit(both, Stages.Vector, 0.9), new Hit(new Source("corpus: c", "c"), Stages.Vector, 0.5) };

        var fused = RetrievalPipeline.Fuse([keyword, vector], 3);

        Assert.Equal([both, onlyKeyword, new Source("corpus: c", "c")], fused);
    }

    [Fact]
    public async Task The_vector_stage_ranks_the_chunk_about_weighing_first_for_a_weighing_question()
    {
        var stage = new VectorStage(new HashingEmbedder(), Corpus.Retriever.Chunks);

        var hits = await stage.SearchAsync("weigh yourself every morning before breakfast on the same scale", PatientContext.Empty, 3, Ct);

        Assert.Equal("corpus: daily-weight", hits[0].Source.Tag);
        Assert.StartsWith("How to weigh yourself each day", hits[0].Source.Text);
        Assert.Equal(new IndexMetadata("hashing-fake", 64, Corpus.Retriever.ChunkCount), stage.Index);
    }

    [Fact]
    public async Task The_corpus_is_embedded_once_and_the_question_once_per_search()
    {
        var embedder = new HashingEmbedder();
        var stage = new VectorStage(embedder, Corpus.Retriever.Chunks);

        await stage.SearchAsync("blood pressure", PatientContext.Empty, 3, Ct);
        await stage.SearchAsync("low glucose", PatientContext.Empty, 3, Ct);

        Assert.Equal(3, embedder.Calls);
    }

    [Fact]
    public void Front_matter_is_parsed_into_lists_and_left_out_of_the_chunks()
    {
        var document = CorpusDocument.Parse("daily-weight", "---\nprogrammes: HeartFailure\nmedicines: Furosemide, Spironolactone\nreadings: Weight\nconditions: Heart failure\n---\n# Daily weight\n\nIntro.\n\n## Why it matters\n\nFluid is heavy.\n");

        Assert.Equal(["HeartFailure"], document.Programmes);
        Assert.Equal(["Furosemide", "Spironolactone"], document.Medicines);
        Assert.Equal(["Weight"], document.Readings);
        Assert.Equal(["Heart failure"], document.Conditions);
        Assert.Equal("Daily weight", document.Title);
        Assert.Equal(["Why it matters Fluid is heavy."], document.Sections);
        Assert.DoesNotContain("programmes", new KeywordRetriever([document]).Chunks[0].Text);
    }

    [Fact]
    public async Task Without_an_embedder_or_a_graph_the_pipeline_answers_from_keywords_and_reports_the_other_stages_skipped()
    {
        var retrieval = await Pipeline(Corpus.Retriever).RetrieveAsync("how do I weigh myself in the morning", Corpus.Ruth, 3, Ct);

        Assert.Equal("corpus: daily-weight", retrieval.Sources[0].Tag);
        Assert.True(retrieval.Sufficient);
        Assert.Equal(
            [(Stages.Keyword, false), (Stages.Vector, true), (Stages.Graph, true), (Stages.Fusion, false), (Stages.Grade, false)],
            retrieval.Stages.Select(s => (s.Stage, s.Skipped)));
        Assert.Equal(retrieval.Sources.Count, retrieval.Stages.Single(s => s.Stage == Stages.Keyword).Hits);
    }

    [Fact]
    public async Task A_stage_that_throws_is_skipped_and_the_others_still_answer()
    {
        var retrieval = await Pipeline(Corpus.Retriever, new ThrowingStage(Stages.Vector)).RetrieveAsync("how do I weigh myself", Corpus.Ruth, 3, Ct);

        Assert.NotEmpty(retrieval.Sources);
        Assert.True(retrieval.Stages.Single(s => s.Stage == Stages.Vector).Skipped);
    }

    [Fact]
    public async Task A_stage_that_times_out_is_skipped_rather_than_cancelling_the_turn()
    {
        var retrieval = await Pipeline(Corpus.Retriever, new ThrowingStage(Stages.Vector, new TaskCanceledException("HttpClient timeout"))).RetrieveAsync("how do I weigh myself", Corpus.Ruth, 3, Ct);

        Assert.NotEmpty(retrieval.Sources);
        Assert.True(retrieval.Stages.Single(s => s.Stage == Stages.Vector).Skipped);
    }

    [Fact]
    public void Graph_anchors_come_from_the_persona_and_from_question_words_that_name_a_node()
    {
        var stage = new GraphStage(new InMemoryKnowledgeGraph(Corpus.Graph), Corpus.Graph);

        var anchors = stage.Anchors("Is my glucose reading related to furosemide, and what about Ruth?", Corpus.Ruth);

        Assert.Equal(["HeartFailure", "Warfarin", "Furosemide", "Weight", "HeartRate", "glucose"], anchors);
    }

    [Fact]
    public async Task The_graph_stage_cites_the_section_a_medicine_is_linked_to_even_when_no_word_matches()
    {
        var stage = new GraphStage(new InMemoryKnowledgeGraph(Corpus.Graph), Corpus.Graph);

        var hits = await stage.SearchAsync("tell me more", new PatientContext([], [], [new("Metformin", "500 mg", "at 08:00", false)], [], [], []), 3, Ct);

        var hit = Assert.Single(hits);
        Assert.Equal("graph: Metformin -> hypoglycaemia-recognition", hit.Source.Tag);
        Assert.StartsWith("Recognising low blood glucose. ", hit.Source.Text);
    }

    private sealed class ThrowingStage(string name, Exception? failure = null) : ISearchStage
    {
        public string Name => name;

        public Task<IReadOnlyList<Hit>> SearchAsync(string question, PatientContext patient, int limit, CancellationToken ct) => throw failure ?? new HttpRequestException("down");
    }
}
