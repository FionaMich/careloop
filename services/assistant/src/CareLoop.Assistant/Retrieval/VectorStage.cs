using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Retrieval;

/// <summary>Which model built the in-memory index; a different model means every chunk must be embedded again.</summary>
public sealed record IndexMetadata(string Model, int Dimension, int ChunkCount);

/// <summary>Cosine similarity between the question and every corpus chunk, embedded once on first use.</summary>
public sealed class VectorStage(IEmbedder embedder, IReadOnlyList<Source> chunks) : ISearchStage
{
    private float[][]? vectors;

    public string Name => Stages.Vector;

    public IndexMetadata? Index { get; private set; }

    public async Task<IReadOnlyList<Hit>> SearchAsync(string question, PatientContext patient, int limit, CancellationToken ct)
    {
        if (!embedder.IsConfigured)
        {
            throw new InvalidOperationException("No embedder is configured.");
        }

        var index = await IndexAsync(ct);
        var query = Normalise((await embedder.EmbedAsync([question], ct))[0]);
        return index
            .Select((vector, i) => new Hit(chunks[i], Stages.Vector, Dot(query, vector)))
            .Where(h => h.Score > 0)
            .OrderByDescending(h => h.Score)
            .Take(limit)
            .ToList();
    }

    private async Task<float[][]> IndexAsync(CancellationToken ct)
    {
        if (vectors is { } ready)
        {
            return ready;
        }

        // A second request arriving before the first finishes embeds again; the result is identical and the window is one startup.
        var embedded = (await embedder.EmbedAsync(chunks.Select(c => c.Text).ToList(), ct)).Select(Normalise).ToArray();
        Index = new IndexMetadata(embedder.Model, embedder.Dimension, embedded.Length);
        vectors = embedded;
        return embedded;
    }

    private static float[] Normalise(float[] vector)
    {
        var length = MathF.Sqrt(vector.Sum(v => v * v));
        return length == 0 ? vector : vector.Select(v => v / length).ToArray();
    }

    private static double Dot(float[] a, float[] b) => a.Length == b.Length ? a.Zip(b, (x, y) => (double)x * y).Sum() : 0;
}
