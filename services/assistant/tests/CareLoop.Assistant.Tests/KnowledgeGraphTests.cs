using CareLoop.Assistant.Retrieval;
using Testcontainers.Neo4j;

namespace CareLoop.Assistant.Tests;

/// <summary>A real Neo4j: the loader must be idempotent and the Cypher must find two-hop paths. Reused across runs like the other containers.</summary>
public sealed class KnowledgeGraphTests : IAsyncLifetime
{
    static KnowledgeGraphTests() => Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");

    private readonly Neo4jContainer neo4j = new Neo4jBuilder("neo4j:5").WithLabel("careloop.service", "assistant").WithReuse(true).Build();

    private Neo4jKnowledgeGraph graph = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await neo4j.StartAsync();
        graph = new Neo4jKnowledgeGraph(new Neo4jOptions { Uri = neo4j.GetConnectionString() });
    }

    public async ValueTask DisposeAsync()
    {
        await graph.DisposeAsync();
        await neo4j.DisposeAsync();
    }

    [Fact]
    public async Task Loading_the_corpus_twice_leaves_the_same_graph_and_a_programme_reaches_its_reading_kinds_section_in_two_hops()
    {
        await graph.LoadAsync(Corpus.Graph, Ct);
        var first = await graph.CountAsync(Ct);
        await graph.LoadAsync(Corpus.Graph, Ct);
        var second = await graph.CountAsync(Ct);

        Assert.Equal(first, second);
        Assert.Equal(Corpus.Graph.Nodes.Count + Corpus.Graph.Sections.Count, first.Nodes);
        Assert.Equal(Corpus.Graph.Edges.Count, first.Relationships);

        var paths = await graph.ExpandAsync(["HeartFailure", "Weight"], 10, Ct);

        var weight = Assert.Single(paths, p => p.SectionSlug == "daily-weight");
        Assert.Equal("Daily weight in heart failure", weight.SectionTitle);
        Assert.Equal(GraphContent.GuidedBy, weight.Relationship);

        var viaMedicine = Assert.Single(await graph.ExpandAsync(["Heart failure"], 10, Ct));
        Assert.Equal(("Heart failure", $"{GraphContent.TreatedBy}->{GraphContent.RelevantTo}", "daily-weight"), (viaMedicine.From, viaMedicine.Relationship, viaMedicine.SectionSlug));
    }
}
