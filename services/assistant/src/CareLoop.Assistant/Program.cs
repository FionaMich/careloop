using Anthropic;
using CareLoop.Assistant.Api;
using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Infrastructure;
using CareLoop.Assistant.Models;
using CareLoop.Assistant.Retrieval;
using CareLoop.Platform;

if (await HealthProbe.RunIfRequestedAsync(args) is { } probeExitCode)
{
    return probeExitCode;
}

// --smoke: one live question for the Ruth persona, no database or broker; prints outcome and token counts, never the key.
if (args.Contains(Smoke.Argument))
{
    return await Smoke.RunAsync();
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
        services.AddSingleton(_ => KeywordRetriever.FromDirectory(Path.Combine(AppContext.BaseDirectory, options.CorpusPath)));
        services.AddSingleton<ISearchStage>(sp => sp.GetRequiredService<KeywordRetriever>());

        var ollama = config.GetSection("Ollama").Get<OllamaOptions>() ?? new OllamaOptions();
        ollama.BaseUrl = config["OLLAMA_BASE_URL"] ?? ollama.BaseUrl;
        services.AddSingleton(ollama);
        if (ollama.BaseUrl.Length > 0)
        {
            services.AddHttpClient<IEmbedder, OllamaEmbedder>(http =>
            {
                http.BaseAddress = new Uri(ollama.BaseUrl);
                http.Timeout = TimeSpan.FromSeconds(10);
            });
            services.AddSingleton<ISearchStage>(sp => new VectorStage(sp.GetRequiredService<IEmbedder>(), sp.GetRequiredService<KeywordRetriever>().Chunks));
        }
        else
        {
            services.AddSingleton<IEmbedder, NullEmbedder>();
        }

        services.AddSingleton<IRetriever, RetrievalPipeline>();
        services.AddSingleton<AnswerEngine>();
        services.AddHttpClient<IPatientContextSource, UpstreamPatientContextSource>(http =>
        {
            http.BaseAddress = new Uri(options.GatewayBaseUrl);
            http.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddScoped<ConversationCommands>();
        return services;
    }

    public static IModelGateway CreateGateway(ModelOptions options, string? apiKey) =>
        string.Equals(options.Provider, AnthropicModelGateway.Provider, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(apiKey)
            ? new AnthropicModelGateway(new AnthropicClient { ApiKey = apiKey, Timeout = TimeSpan.FromSeconds(60), MaxRetries = 1 }, options)
            : new UnavailableModelGateway();
}
