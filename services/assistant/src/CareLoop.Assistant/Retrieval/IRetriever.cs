using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Retrieval;

/// <summary>
/// Finds approved material for a question. Today a keyword scorer over the local corpus; the hybrid, graph and
/// corrective pipeline of section 11 replaces the implementation behind this interface, not its callers.
/// </summary>
public interface IRetriever
{
    IReadOnlyList<Source> Retrieve(string question, int limit = 3);
}
