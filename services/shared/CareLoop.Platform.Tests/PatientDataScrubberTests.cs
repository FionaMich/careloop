using CareLoop.Platform.Logging;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;

namespace CareLoop.Platform.Tests;

public sealed class PatientDataScrubberTests
{
    private static List<LogRecord> LogThroughScrubber(Action<ILogger> write, params string[] canaries)
    {
        var exported = new List<LogRecord>();
        using (var factory = LoggerFactory.Create(b => b.AddOpenTelemetry(o =>
               {
                   o.IncludeFormattedMessage = true;
                   o.AddProcessor(new PatientDataScrubber(canaries));
                   o.AddInMemoryExporter(exported);
               })))
        {
            write(factory.CreateLogger("test"));
        }

        return exported;
    }

    private static string Everything(LogRecord r) =>
        string.Join('|', new[] { r.FormattedMessage, r.Body, r.Exception?.ToString() }
            .Concat(r.Attributes?.Select(a => $"{a.Key}={a.Value}") ?? []));

    [Fact]
    public void Removes_a_canary_name_from_the_message_and_its_structured_value()
    {
        var records = LogThroughScrubber(l => l.LogInformation("Registered {Name}", Canary.GivenName + " " + Canary.FamilyName), Canary.Values.ToArray());

        var text = Everything(Assert.Single(records));
        Assert.DoesNotContain(Canary.FamilyName, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Registered [redacted]", text);
    }

    [Fact]
    public void Matches_canary_values_regardless_of_case()
    {
        var records = LogThroughScrubber(l => l.LogWarning("contact {Email}", Canary.Email.ToUpperInvariant()), Canary.Values.ToArray());

        Assert.DoesNotContain(Canary.Email, Everything(Assert.Single(records)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Removes_a_canary_from_an_exception_message()
    {
        var records = LogThroughScrubber(
            l => l.LogError(new InvalidOperationException($"no record for {Canary.Mrn}"), "lookup failed"),
            Canary.Values.ToArray());

        var record = Assert.Single(records);
        Assert.DoesNotContain(Canary.Mrn, record.Exception!.ToString());
    }

    [Fact]
    public void Leaves_identifiers_and_non_canary_values_untouched()
    {
        var id = Guid.NewGuid();
        var records = LogThroughScrubber(l => l.LogInformation("Enrolled {PatientId} with {Count}", id, 3), Canary.Values.ToArray());

        var record = Assert.Single(records);
        Assert.Equal($"Enrolled {id} with 3", record.FormattedMessage);
        Assert.Contains(record.Attributes!, a => a.Key == "Count" && a.Value is 3);
    }

    [Fact]
    public void Reads_extra_canaries_from_a_comma_separated_list()
    {
        Assert.Equal(["Ada Mwangi", "+1-555-0100"], PatientDataScrubber.ParseList(" Ada Mwangi , +1-555-0100,, "));
        Assert.Empty(PatientDataScrubber.ParseList(null));
    }
}
