using Anthropic;
using CareLoop.Assistant.Api;
using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Infrastructure;
using CareLoop.Assistant.Models;
using CareLoop.Assistant.Retrieval;
using CareLoop.Platform;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

// --smoke [question]: one live question for the Ruth persona, no database or broker; prints outcome and token counts, never the key.
if (args.Contains(Smoke.Argument))
{
    return await Smoke.RunAsync(args.SkipWhile(a => a != Smoke.Argument).Skip(1).FirstOrDefault());
}

var builder = WebApplication.CreateBuilder(args);
builder.AddCareLoopService<AssistantDb>(new CareLoopServiceOptions { ServiceName = "assistant" });
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddAssistant(builder.Configuration);

var app = builder.Build();
app.MapCareLoopDefaults().MapAssistantApi();

await app.RunAsync();
return 0;

public partial class Program;

public static class AssistantServices
{
    /// <summary>Everything above the platform: options, model gateway, corpus retriever, engine, upstream client, commands.</summary>
    public static IServiceCollection AddAssistant(this IServiceCollection services, IConfiguration config)
    {
        var options = config.GetSection("Assistant").Get<ModelOptions>() ?? new ModelOptions();
        options.Provider = config["MODEL_PROVIDER"] ?? options.Provider;
        options.InferenceGeo = config["ANTHROPIC_INFERENCE_GEO"] ?? options.InferenceGeo;
        services.AddSingleton(options);

        var apiKey = config["Anthropic:ApiKey"] ?? config["ANTHROPIC_API_KEY"];
        services.AddSingleton<IModelGateway>(_ => CreateGateway(options, apiKey));
        services.AddHealthChecks().AddCheck<ModelHealthCheck>("model-provider", tags: ["ready"]);

        // The project copies services/assistant/corpus beside the binaries, so the base directory holds it in tests, `dotnet run` and the image.
        var corpus = CorpusDocument.FromDirectory(Path.Combine(AppContext.BaseDirectory, options.CorpusPath));
        services.AddSingleton(new KeywordRetriever(corpus));
        services.AddSingleton<ISearchStage>(sp => sp.GetRequiredService<KeywordRetriever>());
        services.AddSingleton(GraphContent.From(corpus));

        var neo4j = config.GetSection("Neo4j").Get<Neo4jOptions>() ?? new Neo4jOptions();
        neo4j.Uri = config["NEO4J_URI"] ?? neo4j.Uri;
        neo4j.User = config["NEO4J_USER"] ?? neo4j.User;
        neo4j.Password = config["NEO4J_PASSWORD"] ?? neo4j.Password;
        services.AddSingleton(neo4j);
        services.AddSingleton<Neo4jKnowledgeGraph>();
        services.AddSingleton<IKnowledgeGraph>(sp => sp.GetRequiredService<Neo4jKnowledgeGraph>());
        if (neo4j.Uri.Length > 0)
        {
            services.AddSingleton<ISearchStage, GraphStage>();
            services.AddHostedService<GraphLoader>();
        }

        var ollama = config.GetSection("Ollama").Get<OllamaOptions>() ?? new OllamaOptions();
        ollama.BaseUrl = config["OLLAMA_BASE_URL"] ?? ollama.BaseUrl;
        services.AddSingleton(ollama);
        if (ollama.BaseUrl.Length > 0)
        {
            services.AddHttpClient<IEmbedder, OllamaEmbedder>(http =>
            {
                http.BaseAddress = new Uri(ollama.BaseUrl);
                http.Timeout = TimeSpan.FromSeconds(60); // the first call embeds the whole corpus while Ollama loads the model
            });
            services.AddSingleton<ISearchStage>(sp => new VectorStage(sp.GetRequiredService<IEmbedder>(), sp.GetRequiredService<KeywordRetriever>().Chunks));
        }
        else
        {
            services.AddSingleton<IEmbedder, NullEmbedder>();
        }

        services.AddSingleton(config.GetSection("Assistant:Corrective").Get<CorrectiveOptions>() ?? new CorrectiveOptions());
        services.AddSingleton<IRetriever, RetrievalPipeline>();

        services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(AssistantTelemetry.SourceName));
        // LangSmith receives the same spans over OTLP; only synthetic data is traced and no span carries text. The key is a header, never logged.
        if (LangSmithExporter(config) is { } langSmith)
        {
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddOtlpExporter("langsmith", langSmith));
        }
        services.AddSingleton<AnswerEngine>();
        services.AddHttpClient<IPatientContextSource, UpstreamPatientContextSource>(http =>
        {
            http.BaseAddress = new Uri(options.GatewayBaseUrl);
            http.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddScoped<ConversationCommands>();
        return services;
    }

    /// <summary>OTLP exporter settings for LangSmith when LANGSMITH_API_KEY is set; null otherwise. The key becomes a header and is never logged.</summary>
    public static Action<OtlpExporterOptions>? LangSmithExporter(IConfiguration config)
    {
        if (config["LANGSMITH_API_KEY"] is not { Length: > 0 } key) return null;
        var endpoint = (config["LANGSMITH_ENDPOINT"] ?? "https://api.smith.langchain.com").TrimEnd('/');
        var project = config["LANGSMITH_PROJECT"] ?? "careloop-assistant";
        return exporter =>
        {
            exporter.Endpoint = new Uri($"{endpoint}/otel/v1/traces");
            exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
            exporter.Headers = $"x-api-key={key},Langsmith-Project={project}";
        };
    }

    public static IModelGateway CreateGateway(ModelOptions options, string? apiKey) =>
        string.Equals(options.Provider, AnthropicModelGateway.Provider, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(apiKey)
            ? new AnthropicModelGateway(new AnthropicClient { ApiKey = apiKey, Timeout = TimeSpan.FromSeconds(60), MaxRetries = 1 }, options)
            : new UnavailableModelGateway();
}
