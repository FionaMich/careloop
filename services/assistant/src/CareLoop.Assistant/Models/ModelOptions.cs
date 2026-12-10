namespace CareLoop.Assistant.Models;

/// <summary>
/// Bound from the <c>Assistant</c> section. <c>Models</c> overrides the model per role (<c>Assistant:Models:verify</c>).
/// The key is read separately from <c>Anthropic:ApiKey</c> (user-secrets, Key Vault) or <c>ANTHROPIC_API_KEY</c>.
/// </summary>
public sealed class ModelOptions
{
    public const string DefaultModel = "claude-opus-5-5";

    public string Provider { get; set; } = "anthropic";

    public string InferenceGeo { get; set; } = "us";

    public Dictionary<string, string> Models { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int AnswerMaxTokens { get; set; } = 1024;

    public int VerifyMaxTokens { get; set; } = 512;

    public int GradeMaxTokens { get; set; } = 128;

    public int RewriteMaxTokens { get; set; } = 128;

    public string EmergencyNumber { get; set; } = "911";

    /// <summary>Where care-record, readings and care-coordination are reached: the YARP gateway, prefix per service.</summary>
    public string GatewayBaseUrl { get; set; } = "http://gateway:8080";

    /// <summary>Folder of approved material, relative to the application base directory.</summary>
    public string CorpusPath { get; set; } = "corpus";

    public string ModelFor(string role) => Models.TryGetValue(role, out var model) && !string.IsNullOrWhiteSpace(model) ? model : DefaultModel;
}
