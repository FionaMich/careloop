using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Neo4j.Driver;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// The guideline knowledge graph as the corpus front matter describes it: programmes, medicines, reading kinds and
/// conditions linked to the sections about them. No patient data; the patient's own entities are anchors at query time.
/// </summary>
public sealed record GraphContent(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, IReadOnlyList<GraphSection> Sections)
{
    public const string Programme = "Programme";
    public const string Medicine = "Medicine";
    public const string ReadingKind = "ReadingKind";
    public const string Condition = "Condition";
    public const string Section = "Section";

    public const string GuidedBy = "GUIDED_BY";
    public const string RelevantTo = "RELEVANT_TO";
    public const string ExplainedIn = "EXPLAINED_IN";
    public const string TreatedBy = "TREATED_BY";
    public const string Monitors = "MONITORS";

    /// <summary>Every named node, so a question word can be matched to an anchor without a round trip.</summary>
    public IReadOnlySet<string> NodeNames { get; } = Nodes.Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static GraphContent From(IEnumerable<CorpusDocument> documents)
    {
        var nodes = new HashSet<GraphNode>();
        var edges = new HashSet<GraphEdge>();
        var sections = new List<GraphSection>();
        foreach (var d in documents)
        {
            sections.Add(new(d.Slug, d.Title, string.Join(" ", d.Sections), $"{d.Slug}.md"));
            foreach (var p in d.Programmes)
            {
                nodes.Add(new(Programme, p));
                edges.Add(new(Programme, p, GuidedBy, Section, d.Slug));
                foreach (var r in d.Readings)
                {
                    edges.Add(new(Programme, p, Monitors, ReadingKind, r));
                }
            }

            foreach (var m in d.Medicines)
            {
                nodes.Add(new(Medicine, m));
                edges.Add(new(Medicine, m, RelevantTo, Section, d.Slug));
            }

            foreach (var r in d.Readings)
            {
                nodes.Add(new(ReadingKind, r));
                edges.Add(new(ReadingKind, r, ExplainedIn, Section, d.Slug));
            }

            foreach (var c in d.Conditions)
            {
                nodes.Add(new(Condition, c));
                foreach (var m in d.Medicines)
                {
                    edges.Add(new(Condition, c, TreatedBy, Medicine, m));
                }
            }
        }

        return new(nodes.ToList(), edges.ToList(), sections);
    }
}

public sealed record GraphNode(string Label, string Name);

/// <summary><see cref="To"/> is a section slug when <see cref="ToLabel"/> is Section, otherwise a node name.</summary>
public sealed record GraphEdge(string FromLabel, string From, string Type, string ToLabel, string To);

public sealed record GraphSection(string Slug, string Title, string Text, string Document);

/// <summary>The graph in Neo4j. Not configured when there is no uri: the stage is skipped and the loader never runs.</summary>
public sealed class Neo4jKnowledgeGraph(Neo4jOptions options) : IKnowledgeGraph, IAsyncDisposable
{
    private const string Expand = """
        UNWIND $anchors AS anchor
        MATCH (n) WHERE n.name IS NOT NULL AND toLower(n.name) = toLower(anchor)
        MATCH path = (n)-[*1..2]->(s:Section)
        WITH s, n.name AS from, length(path) AS hops,
             reduce(acc = '', r IN relationships(path) | acc + CASE WHEN acc = '' THEN '' ELSE '->' END + type(r)) AS rel
        ORDER BY hops, s.slug, from
        WITH s, collect({from: from, rel: rel, hops: hops})[0] AS best
        RETURN best.from AS from, best.rel AS relationship, s.slug AS slug, s.title AS title, s.text AS text, best.hops AS hops
        ORDER BY hops, slug
        LIMIT $limit
        """;

    private readonly Lazy<IDriver> driver = new(() => GraphDatabase.Driver(options.Uri, options.Password.Length > 0 ? AuthTokens.Basic(options.User, options.Password) : AuthTokens.None));

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Uri);

    public async Task<IReadOnlyList<GraphPath>> ExpandAsync(IReadOnlyList<string> anchors, int limit, CancellationToken ct)
    {
        if (anchors.Count == 0)
        {
            return [];
        }

        var result = await driver.Value.ExecutableQuery(Expand).WithParameters(new { anchors, limit }).ExecuteAsync(ct);
        return result.Result.Select(r => new GraphPath(r["from"].As<string>(), r["relationship"].As<string>(), r["slug"].As<string>(), r["title"].As<string>(), r["text"].As<string>())).ToList();
    }

    /// <summary>MERGE only, so running it again, or on two replicas at once, leaves the same graph.</summary>
    public async Task LoadAsync(GraphContent content, CancellationToken ct)
    {
        foreach (var byLabel in content.Nodes.GroupBy(n => n.Label))
        {
            await RunAsync($"UNWIND $names AS name MERGE (:{byLabel.Key} {{name: name}})", new { names = byLabel.Select(n => n.Name).ToList() }, ct);
        }

        await RunAsync(
            $"UNWIND $sections AS s MERGE (n:{GraphContent.Section} {{slug: s.slug}}) SET n.title = s.title, n.text = s.text, n.document = s.document",
            new { sections = content.Sections.Select(s => new Dictionary<string, object> { ["slug"] = s.Slug, ["title"] = s.Title, ["text"] = s.Text, ["document"] = s.Document }).ToList() },
            ct);
        foreach (var byShape in content.Edges.GroupBy(e => (e.FromLabel, e.Type, e.ToLabel)))
        {
            var key = byShape.Key.ToLabel == GraphContent.Section ? "slug" : "name";
            await RunAsync(
                $"UNWIND $pairs AS p MATCH (a:{byShape.Key.FromLabel} {{name: p.from}}) MATCH (b:{byShape.Key.ToLabel} {{{key}: p.to}}) MERGE (a)-[:{byShape.Key.Type}]->(b)",
                new { pairs = byShape.Select(e => new Dictionary<string, object> { ["from"] = e.From, ["to"] = e.To }).ToList() },
                ct);
        }
    }

    public async Task<(int Nodes, int Relationships)> CountAsync(CancellationToken ct)
    {
        var nodes = await driver.Value.ExecutableQuery("MATCH (n) RETURN count(n) AS c").ExecuteAsync(ct);
        var relationships = await driver.Value.ExecutableQuery("MATCH ()-[r]->() RETURN count(r) AS c").ExecuteAsync(ct);
        return (nodes.Result[0]["c"].As<int>(), relationships.Result[0]["c"].As<int>());
    }

    public ValueTask DisposeAsync() => driver.IsValueCreated ? driver.Value.DisposeAsync() : ValueTask.CompletedTask;

    private Task RunAsync(string cypher, object parameters, CancellationToken ct) => driver.Value.ExecutableQuery(cypher).WithParameters(parameters).ExecuteAsync(ct);
}

/// <summary>Builds the graph from the corpus once at startup. A graph that is down is a warning, not a failed start: the stage is skipped per request.</summary>
public sealed class GraphLoader(Neo4jKnowledgeGraph graph, GraphContent content, ILogger<GraphLoader> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await graph.LoadAsync(content, cancellationToken);
            var (nodes, relationships) = await graph.CountAsync(cancellationToken);
            logger.LogInformation("Knowledge graph loaded: {Nodes} nodes, {Relationships} relationships", nodes, relationships);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning("Knowledge graph not loaded: {Reason}", e.GetType().Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
