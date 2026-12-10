using System.Text.RegularExpressions;
using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// GraphRAG: the patient's programmes, medicines, reading kinds and alert kinds, plus any question word that names a
/// graph node, are expanded through the guideline graph to the sections linked to them. Only names leave the service.
/// </summary>
public sealed partial class GraphStage(IKnowledgeGraph graph, GraphContent content) : ISearchStage
{
    public string Name => Stages.Graph;

    public async Task<IReadOnlyList<Hit>> SearchAsync(string question, PatientContext patient, int limit, CancellationToken ct)
    {
        if (!graph.IsConfigured)
        {
            throw new InvalidOperationException("No knowledge graph is configured.");
        }

        var paths = await graph.ExpandAsync(Anchors(question, patient), limit, ct);
        return paths.Select((p, i) => new Hit(new Source($"graph: {p.From} -> {p.SectionSlug}", $"{p.SectionTitle}. {p.Text}"), Stages.Graph, 1.0 / (i + 1))).ToList();
    }

    public IReadOnlyList<string> Anchors(string question, PatientContext patient) =>
        patient.Programmes
            .Concat(patient.Medicines.Select(m => m.Name))
            .Concat(patient.Readings.Select(r => r.Kind))
            .Concat(patient.Alerts.Select(a => a.Kind))
            .Concat(Word().Matches(question).Select(m => m.Value).Where(content.NodeNames.Contains))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    [GeneratedRegex("[A-Za-z]+")]
    private static partial Regex Word();
}
