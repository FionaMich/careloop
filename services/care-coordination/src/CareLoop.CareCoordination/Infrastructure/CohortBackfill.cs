using CareLoop.CareCoordination.Domain;
using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareCoordination.Infrastructure;

/// <summary>
/// Writes a year of case history for the synthetic cohort, so the journey chart has a realistic population behind it.
/// Every case goes through the domain's own methods (open, acknowledge, assign, close), with priority from
/// <see cref="PriorityRules"/>. It writes history, not live work, so it publishes no events. A member who already has
/// a case is skipped, which makes a rerun harmless. Only enrolled members get cases, because alerts open only for them.
/// </summary>
public sealed class CohortBackfill(CareCoordinationDb db, TimeProvider clock, ILogger<CohortBackfill> logger)
{
    private static readonly Dictionary<string, (string Kind, double Weight)[]> KindsByProgramme = new()
    {
        ["Hypertension"] = [("BloodPressure", 0.75), ("HeartRate", 0.15), ("Weight", 0.10)],
        ["Diabetes"] = [("Glucose", 0.70), ("BloodPressure", 0.20), ("Weight", 0.10)],
        ["HeartFailure"] = [("Weight", 0.50), ("HeartRate", 0.25), ("BloodPressure", 0.25)],
    };

    private static readonly Dictionary<Priority, (string Outcome, double Weight)[]> OutcomesByPriority = new()
    {
        [Priority.Urgent] = [("ESCALATED-GP", 0.45), ("RESOLVED-VISIT", 0.30), ("RESOLVED-CALL", 0.25)],
        [Priority.High] = [("RESOLVED-CALL", 0.45), ("RESOLVED-VISIT", 0.25), ("ESCALATED-GP", 0.20), ("NO-ACTION-NEEDED", 0.10)],
        [Priority.Medium] = [("RESOLVED-CALL", 0.55), ("NO-ACTION-NEEDED", 0.25), ("RESOLVED-VISIT", 0.15), ("ESCALATED-GP", 0.05)],
        [Priority.Low] = [("RESOLVED-CALL", 0.45), ("NO-ACTION-NEEDED", 0.45), ("RESOLVED-VISIT", 0.10)],
    };

    // Median hours to first contact by priority (the care team answers urgent cases first), and the share of cases whose
    // alerts resolve on their own before anyone calls.
    private static readonly Dictionary<Priority, (double MedianHours, double ClosedBeforeContact)> Response = new()
    {
        [Priority.Urgent] = (1.5, 0.0),
        [Priority.High] = (6, 0.03),
        [Priority.Medium] = (18, 0.08),
        [Priority.Low] = (40, 0.15),
    };

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var existing = (await db.Cases.Select(c => c.PatientId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var added = 0;
        var members = 0;
        foreach (var member in SyntheticCohort.Members.Where(m => m.Programme is not null && !existing.Contains(m.PatientId)))
        {
            var tier = Enum.Parse<CareTier>(member.Tier);
            // PatientEnrolled events from the same seed run may be writing this row at the same moment, so insert or skip.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO patient_contexts (patient_id, programme, tier, enrolled_at) VALUES ({member.PatientId}, {member.Programme}, {tier.ToString()}, {now.AddYears(-2)}) ON CONFLICT (patient_id) DO NOTHING",
                cancellationToken);

            var random = SyntheticCohort.RandomFor(member.Index, "cases");
            var count = 1 + (random.NextDouble() < 0.25 + (0.2 * (int)tier) ? 1 : 0) + (tier == CareTier.High && random.NextDouble() < 0.3 ? 1 : 0);
            var opened = Enumerable.Range(0, count).Select(_ => now.AddHours(-random.NextDouble() * 365 * 24)).Order().ToArray();
            for (var i = 0; i < opened.Length; i++)
            {
                db.Cases.Add(Build(random, member.PatientId, member.Programme!, tier, opened[i], latest: i == opened.Length - 1, now));
                added++;
            }

            if (++members % 100 == 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Cohort cases added: {Count}", added);
        return added;
    }

    private static Case Build(Random random, Guid patientId, string programme, CareTier tier, DateTimeOffset openedAt, bool latest, DateTimeOffset now)
    {
        var kind = Pick(random, KindsByProgramme[programme]);
        var priority = PriorityRules.For(tier, kind);
        var alertId = NextGuid(random);
        var reason = CaseReason.Alert(alertId, patientId, kind, NextGuid(random), openedAt);
        var @case = Case.Open(patientId, reason, priority, openedAt);

        var (median, closedBeforeContact) = Response[priority];
        var contactAt = openedAt.AddHours(LogNormal(random, median, 0.9));
        var closeAt = contactAt.AddHours(LogNormal(random, 72, 0.8));
        var age = now - openedAt;
        // Only a patient's latest case can still be live: one open case per patient, as the handlers keep it.
        var live = latest && (age < TimeSpan.FromDays(3) || (age < TimeSpan.FromDays(21) && random.NextDouble() < 0.5));

        if (random.NextDouble() < closedBeforeContact)
        {
            var resolvedAt = openedAt.AddHours(LogNormal(random, 20, 0.6));
            if (!live || resolvedAt < now)
            {
                @case.CloseAlert(alertId, Min(resolvedAt, now));
            }

            return @case;
        }

        if (contactAt >= now)
        {
            // Nobody has called yet. A case that is not live still has to close, or the patient would hold two open cases.
            if (!live)
            {
                @case.CloseAlert(alertId, now);
            }

            return @case;
        }

        @case.Acknowledge(reason.Id, contactAt);
        @case.Assign($"staff-nurse-{random.Next(1, 7):D2}");
        if (!live)
        {
            @case.Close(Pick(random, OutcomesByPriority[priority]), Min(closeAt, now));
        }

        return @case;
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static double LogNormal(Random random, double median, double sigma)
    {
        // Box-Muller: a normal draw, scaled so the median lands where asked.
        var normal = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        return median * Math.Exp(sigma * normal);
    }

    private static string Pick(Random random, (string Value, double Weight)[] options)
    {
        var roll = random.NextDouble() * options.Sum(o => o.Weight);
        foreach (var (value, weight) in options)
        {
            roll -= weight;
            if (roll <= 0)
            {
                return value;
            }
        }

        return options[^1].Value;
    }

    private static Guid NextGuid(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
