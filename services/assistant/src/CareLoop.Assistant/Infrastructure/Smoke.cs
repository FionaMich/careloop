using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Models;
using CareLoop.Assistant.Retrieval;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace CareLoop.Assistant.Infrastructure;

/// <summary>
/// <c>dotnet run -- --smoke</c>: proves the live provider path end to end with Ruth's synthetic records held in memory.
/// Reads the key from user-secrets, the environment or the repository's git-ignored <c>.env</c>; prints no text from either.
/// </summary>
public static class Smoke
{
    public const string Argument = "--smoke";
    public const string Question = "how do I measure my blood pressure at home";

    // Ruth, heart failure, high tier: warfarin and furosemide, weight creeping up. Mirrors the care-record and readings seeders.
    public static readonly PatientContext Ruth = new(
        ["Ruth Wanjiru", "Wanjiru", "SYN-0001"],
        ["HeartFailure"],
        [new("Warfarin", "5 mg", "at 18:00", true), new("Furosemide", "40 mg", "at 08:00", false)],
        [new("Weight", "75.9 kg", new DateOnly(2026, 12, 8)), new("HeartRate", "74 bpm", new DateOnly(2026, 12, 8)), new("Weight", "78.3 kg", new DateOnly(2026, 12, 9))],
        [new("Weight", "Raised", new DateOnly(2026, 12, 9))],
        [new("Open", "High", new DateOnly(2026, 12, 9))]);

    public static async Task<int> RunAsync(string? question = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(DotEnv(FindUp(".env")))
            .AddUserSecrets<AssistantDb>(optional: true)
            .AddEnvironmentVariables()
            .Build();
        var options = config.GetSection("Assistant").Get<ModelOptions>() ?? new ModelOptions();
        options.InferenceGeo = config["ANTHROPIC_INFERENCE_GEO"] ?? options.InferenceGeo;
        var gateway = AssistantServices.CreateGateway(options, config["Anthropic:ApiKey"] ?? config["ANTHROPIC_API_KEY"]);
        if (!gateway.IsConfigured)
        {
            Console.Error.WriteLine("smoke: no ANTHROPIC_API_KEY (user-secrets, environment or .env); skipped");
            return 2;
        }

        var corpus = FindUp(Path.Combine("services", "assistant", "corpus")) ?? Path.Combine(AppContext.BaseDirectory, "corpus");
        // Whatever is configured joins the pipeline: Ollama (OLLAMA_BASE_URL) and Neo4j (NEO4J_URI); the rest is reported skipped.
        var documents = CorpusDocument.FromDirectory(corpus);
        var keyword = new KeywordRetriever(documents);
        var stages = new List<ISearchStage> { keyword };
        if (config["OLLAMA_BASE_URL"] is { Length: > 0 } ollamaUrl)
        {
            var http = new HttpClient { BaseAddress = new Uri(ollamaUrl), Timeout = TimeSpan.FromSeconds(60) };
            stages.Add(new VectorStage(new OllamaEmbedder(http, new OllamaOptions { BaseUrl = ollamaUrl }), keyword.Chunks));
        }

        if (config["NEO4J_URI"] is { Length: > 0 } neo4jUri)
        {
            var content = GraphContent.From(documents);
            var graph = new Neo4jKnowledgeGraph(new Neo4jOptions { Uri = neo4jUri, User = config["NEO4J_USER"] ?? "neo4j", Password = config["NEO4J_PASSWORD"] ?? "" });
            await graph.LoadAsync(content, CancellationToken.None);
            stages.Add(new GraphStage(graph, content));
        }

        var pipeline = new RetrievalPipeline(stages, gateway, new CorrectiveOptions(), NullLogger<RetrievalPipeline>.Instance);
        var engine = new AnswerEngine(gateway, pipeline, options);
        // Same spans as the service, so a smoke turn shows up in LangSmith when LANGSMITH_API_KEY is set.
        using var tracing = AssistantServices.LangSmithExporter(config) is { } langSmith
            ? Sdk.CreateTracerProviderBuilder().ConfigureResource(r => r.AddService("careloop-assistant-smoke")).AddSource(AssistantTelemetry.SourceName).AddOtlpExporter(langSmith).Build()
            : null;
        Turn turn;
        try
        {
            turn = await engine.AnswerAsync(question ?? Question, Ruth, CancellationToken.None);
        }
        catch (ModelUnavailableException e)
        {
            // The message names the exception type only (for example AnthropicUnauthorizedException), never the key.
            Console.Error.WriteLine($"smoke: {e.Message}");
            return 1;
        }

        Console.WriteLine($"question: {question ?? Question}");
        Console.WriteLine($"outcome:  {turn.Outcome}");
        Console.WriteLine($"answer:   {turn.Answer}");
        Console.WriteLine($"cites:    {string.Join(", ", turn.Citations)}");
        foreach (var stage in turn.Retrieval?.Stages ?? [])
        {
            Console.WriteLine($"{stage.Stage,-8} hits={stage.Hits} ms={stage.Milliseconds}{(stage.Skipped ? " skipped" : "")}");
        }

        Console.WriteLine($"grade:    sufficient={turn.Retrieval?.Sufficient} rewritten={turn.Retrieval?.RewrittenQuestion is not null}");
        foreach (var call in turn.Calls)
        {
            Console.WriteLine($"{call.Role,-7} model={call.Model} region={call.Region} in={call.InputTokens} out={call.OutputTokens} latency={call.LatencyMs}ms");
        }

        return turn.Outcome == Outcome.Answered ? 0 : 1;
    }

    private static string? FindUp(string relative)
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate) || Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<KeyValuePair<string, string?>> DotEnv(string? path) =>
        path is null
            ? []
            : File.ReadLines(path)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith('#') && l.Contains('='))
                .Select(l => l.Split('=', 2))
                .Select(kv => new KeyValuePair<string, string?>(kv[0].Trim(), kv[1].Trim().Trim('"')));
}
