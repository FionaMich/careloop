using CareLoop.CareCoordination.Api;
using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using FsCheck;
using FsCheck.Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace CareLoop.CareCoordination.Tests;

public sealed class WorklistOrderTests(IntegrationFixture fixture)
{
    [Property(MaxTest = 15)]
    public bool The_worklist_is_non_increasing_in_priority_and_non_decreasing_in_opened_time_within_a_priority((Priority Priority, ushort MinutesAgo)[] cases)
    {
        var programme = Harness.NewProgramme();
        var now = DateTimeOffset.UtcNow;
        using (var scope = fixture.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CareCoordinationDb>();
            foreach (var (priority, minutesAgo) in cases)
            {
                var patient = Guid.NewGuid();
                db.PatientContexts.Add(new PatientContext(patient, programme, CareTier.Medium, now));
                db.Cases.Add(Case.Open(patient, CaseReason.Alert(Guid.NewGuid(), patient, "Weight", Guid.NewGuid(), now), priority, now.AddMinutes(-minutesAgo)));
            }

            db.SaveChanges();
        }

        var listed = new Harness(fixture).WorklistAsync($"programme={programme}").GetAwaiter().GetResult();

        return listed.Count == cases.Length
               && listed.Zip(listed.Skip(1)).All(pair =>
                   pair.First.Priority > pair.Second.Priority
                   || (pair.First.Priority == pair.Second.Priority && pair.First.OpenedAt <= pair.Second.OpenedAt));
    }
}
