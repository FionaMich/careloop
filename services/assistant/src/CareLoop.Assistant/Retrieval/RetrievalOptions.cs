namespace CareLoop.Assistant.Retrieval;

/// <summary>Bound from <c>Ollama</c>; <c>OLLAMA_BASE_URL</c> overrides the base url. Empty means the vector stage is skipped.</summary>
public sealed class OllamaOptions
{
    public string BaseUrl { get; set; } = "";

    public string EmbeddingModel { get; set; } = "embeddinggemma:300m";
}

/// <summary>Bound from <c>Neo4j</c>; <c>NEO4J_URI</c>, <c>NEO4J_USER</c> and <c>NEO4J_PASSWORD</c> override. Empty uri means the graph stage is skipped.</summary>
public sealed class Neo4jOptions
{
    public string Uri { get; set; } = "";

    public string User { get; set; } = "neo4j";

    public string Password { get; set; } = "";
}

/// <summary>Bound from <c>Assistant:Corrective</c>. Off, the pipeline never grades or rewrites, so the eval can measure what correction adds.</summary>
public sealed class CorrectiveOptions
{
    public bool Enabled { get; set; } = true;
}
