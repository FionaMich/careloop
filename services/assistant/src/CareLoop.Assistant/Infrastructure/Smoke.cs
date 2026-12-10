using CareLoop.Assistant.Domain;
using CareLoop.Assistant.Models;
using CareLoop.Assistant.Retrieval;
using Microsoft.Extensions.Configuration;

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

    public static async Task<int> RunAsync()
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
        var pipeline = new RetrievalPipeline([KeywordRetriever.FromDirectory(corpus)], Microsoft.Extensions.Logging.Abstractions.NullLogger<RetrievalPipeline>.Instance);
        var engine = new AnswerEngine(gateway, pipeline, options);
        Turn turn;
        try
        {
            turn = await engine.AnswerAsync(Question, Ruth, CancellationToken.None);
        }
        catch (ModelUnavailableException e)
        {
            // The message names the exception type only (for example AnthropicUnauthorizedException), never the key.
            Console.Error.WriteLine($"smoke: {e.Message}");
            return 1;
        }

        Console.WriteLine($"question: {Question}");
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
