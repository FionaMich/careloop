using CareLoop.CareCoordination.Domain;
using CareLoop.CareCoordination.Infrastructure;
using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CareLoop.CareCoordination.Tests;

// Writes about 1,400 cases into the shared database; run alone so it does not starve the event-driven tests' waits.
[CollectionDefinition(DisableParallelization = true)]
public sealed class CohortBackfillCollection;

[Collection(typeof(CohortBackfillCollection))]
public sealed class CohortBackfillTests(IntegrationFixture fixture)
{
    [Fact]
    public async Task The_cohort_backfill_writes_a_year_of_valid_cases_once_and_a_rerun_adds_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        int first, second;
        using (var scope = fixture.App.Services.CreateScope())
        {
            first = await scope.ServiceProvider.GetRequiredService<CohortBackfill>().RunAsync(ct);
        }

        using (var scope = fixture.App.Services.CreateScope())
        {
            second = await scope.ServiceProvider.GetRequiredService<CohortBackfill>().RunAsync(ct);
        }

        Assert.Equal(0, second);
        var enrolled = SyntheticCohort.Members.Where(m => m.Programme is not null).ToDictionary(m => m.PatientId);
        using var check = fixture.App.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<CareCoordinationDb>();
        var ids = enrolled.Keys.ToList();
        var cases = await db.Cases.AsNoTracking().Include(c => c.Reasons).Where(c => ids.Contains(c.PatientId)).ToListAsync(ct);

        Assert.InRange(first, 900, 2500);
        Assert.Equal(enrolled.Count, cases.Select(c => c.PatientId).Distinct().Count());
        Assert.All(cases.GroupBy(c => c.PatientId), g => Assert.True(g.Count(c => c.State != CaseState.Closed) <= 1, "one live case per patient"));
        Assert.All(cases, c =>
        {
            var reason = Assert.Single(c.Reasons);
            Assert.Equal(PriorityRules.For(Enum.Parse<CareTier>(enrolled[c.PatientId].Tier), reason.AlertKind), c.Priority);
            Assert.True(reason.AcknowledgedAt is null || reason.AcknowledgedAt > c.OpenedAt, "contact comes after the case opens");
            Assert.True(c.State != CaseState.Closed || (c.ClosedAt >= c.OpenedAt && c.OutcomeCode is not null), "a closed case has an outcome");
            Assert.True(c.OpenedAt > DateTimeOffset.UtcNow.AddDays(-366), "history stays inside a year");
        });
    }
}
