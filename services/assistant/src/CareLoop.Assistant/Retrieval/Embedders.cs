using System.Net.Http.Json;

namespace CareLoop.Assistant.Retrieval;

/// <summary>EmbeddingGemma through a local Ollama: <c>POST /api/embed</c>. Chunk text is approved material, never patient data.</summary>
public sealed class OllamaEmbedder(HttpClient http, OllamaOptions options) : IEmbedder
{
    public string Model => options.EmbeddingModel;

    /// <summary>Known after the first call; zero before. Stored with the index so a model change forces a re-embed.</summary>
    public int Dimension { get; private set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.BaseUrl);

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("/api/embed", new { model = options.EmbeddingModel, input = texts }, ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<EmbedResponse>(ct) ?? throw new InvalidOperationException("Ollama returned no body.");
        Dimension = body.Embeddings.FirstOrDefault()?.Length ?? Dimension;
        return body.Embeddings;
    }

    private sealed record EmbedResponse(float[][] Embeddings);
}

/// <summary>Wired when no Ollama base url is set: the vector stage is reported skipped, never called.</summary>
public sealed class NullEmbedder : IEmbedder
{
    public string Model => "none";

    public int Dimension => 0;

    public bool IsConfigured => false;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) => throw new InvalidOperationException("No embedder is configured.");
}
