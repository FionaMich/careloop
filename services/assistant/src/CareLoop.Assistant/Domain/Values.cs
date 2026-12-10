namespace CareLoop.Assistant.Domain;

/// <summary>How a turn ended. Stored as a name in messages and ai_events; the eval golden set uses the same names.</summary>
public enum Outcome { Answered, Refused, EmergencyPath, Handover, Unavailable }

public enum MessageRole { Patient, Assistant }

/// <summary>Which prompt a model call served. Gate rows record a turn the model never saw.</summary>
public enum CallRole { Gate, Answer, Verify, Grade, Rewrite }

/// <summary>One piece of evidence the answer may cite, by the tag the patient sees, for example <c>[corpus: daily-weight]</c>.</summary>
public sealed record Source(string Tag, string Text);

public sealed record Medicine(string Name, string Dose, string Schedule, bool HighRisk);

public sealed record Reading(string Kind, string Value, DateOnly Date);

public sealed record Alert(string Kind, string Status, DateOnly RaisedOn);

public sealed record OpenCase(string State, string Priority, DateOnly OpenedOn);

/// <summary>
/// The patient's own records, as fetched through the gateway. Identifiers are kept only so the identifier screen
/// can remove them from every prompt and answer; they are never rendered into a prompt themselves.
/// </summary>
public sealed record PatientContext(
    IReadOnlyList<string> Identifiers,
    IReadOnlyList<string> Programmes,
    IReadOnlyList<Medicine> Medicines,
    IReadOnlyList<Reading> Readings,
    IReadOnlyList<Alert> Alerts,
    IReadOnlyList<OpenCase> Cases)
{
    public static readonly PatientContext Empty = new([], [], [], [], [], []);

    /// <summary>Renders the records as citable sources: one <c>[care plan]</c> block and one <c>[readings yyyy-MM-dd]</c> per day.</summary>
    public IEnumerable<Source> ToSources()
    {
        var plan = new List<string>();
        if (Programmes.Count > 0)
        {
            plan.Add($"Programmes: {string.Join(", ", Programmes)}.");
        }

        plan.AddRange(Medicines.Select(m => $"Medicine {m.Name} {m.Dose}, {m.Schedule}{(m.HighRisk ? ", high risk: the care team handles questions about it" : "")}."));
        plan.AddRange(Alerts.Select(a => $"Alert on {a.Kind} readings, status {a.Status}, raised {a.RaisedOn:yyyy-MM-dd}."));
        plan.AddRange(Cases.Select(c => $"Care team case {c.State}, priority {c.Priority}, opened {c.OpenedOn:yyyy-MM-dd}."));
        if (plan.Count > 0)
        {
            yield return new Source("care plan", string.Join(" ", plan));
        }

        foreach (var day in Readings.GroupBy(r => r.Date).OrderByDescending(g => g.Key))
        {
            yield return new Source($"readings {day.Key:yyyy-MM-dd}", string.Join(" ", day.Select(r => $"{r.Kind} {r.Value}.")));
        }
    }
}
