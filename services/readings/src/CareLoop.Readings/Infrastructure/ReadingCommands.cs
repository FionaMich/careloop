using CareLoop.Platform;
using CareLoop.Readings.Api;
using CareLoop.Readings.Domain;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace CareLoop.Readings.Infrastructure;

public sealed record NewReading(Guid Id, Guid PatientId, Measurement Measurement, DateTimeOffset RecordedAt, ReadingSource Source);

public sealed record RecordedReading(Reading Reading, Guid? AlertId, bool IsNew);

/// <summary>
/// Every write: load, apply the domain rule, then save the change and its events in one transaction through
/// the outbox, so an event is published if and only if the change committed.
/// </summary>
public sealed class ReadingCommands(IDbContextOutbox<ReadingsDb> outbox, TimeProvider clock)
{
    // shortcut: thresholds see this patient's last 50 readings of the kind; enough for daily readings and a
    // 3-day rise window. Raise it, or query by window, if a threshold needs more history.
    private const int HistoryDepth = 50;

    private ReadingsDb Db => outbox.DbContext;

    /// <summary>
    /// Stores the reading and raises or extends an alert when a threshold of an enrolled programme is breached.
    /// The same id sent twice returns the first result, so a phone can resend after a lost response.
    /// Two breaching readings for one patient and kind racing to open the first alert: the loser fails on the
    /// one-open-alert index with 409 and its resend, with the same id, attaches to the winner's alert.
    /// </summary>
    public async Task<RecordedReading> RecordAsync(NewReading command, CancellationToken cancellationToken)
    {
        if (await Db.Readings.SingleOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is { } existing)
        {
            if (existing.PatientId != command.PatientId)
            {
                throw new DomainRuleViolation("reading-id-taken", "This reading id belongs to another record.");
            }

            var alertId = await Db.AlertReadings.Where(a => a.ReadingId == existing.Id).Select(a => (Guid?)a.AlertId).FirstOrDefaultAsync(cancellationToken);
            return new RecordedReading(existing, alertId, IsNew: false);
        }

        var now = clock.GetUtcNow();
        var reading = Reading.Record(command.Id, command.PatientId, command.Measurement, command.RecordedAt, command.Source, now);
        Db.Readings.Add(reading);
        await outbox.PublishAsync(new ReadingRecorded(reading.Id, reading.PatientId, reading.Kind, reading.Systolic, reading.Diastolic, reading.Value, reading.RecordedAt));

        var alert = await EvaluateAsync(reading, now, cancellationToken);
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        return new RecordedReading(reading, alert?.Id, IsNew: true);
    }

    public async Task<Alert?> ApplyAsync(Guid alertId, AlertAction action, CancellationToken cancellationToken)
    {
        var alert = await Db.Alerts.Include(a => a.Readings).SingleOrDefaultAsync(a => a.Id == alertId, cancellationToken);
        if (alert is null)
        {
            return null;
        }

        if (alert.Apply(action, clock.GetUtcNow()) && alert.Status == AlertStatus.Closed)
        {
            await outbox.PublishAsync(new AlertClosed(alert.Id, alert.PatientId, alert.Kind));
        }

        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        return alert;
    }

    public async Task<Threshold> SetThresholdAsync(Programme programme, Metric metric, ThresholdRule rule, decimal? lower, decimal? upper, int? windowDays, int consecutiveRequired, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var threshold = await Db.Thresholds.SingleOrDefaultAsync(t => t.Programme == programme && t.Metric == metric, cancellationToken);
        if (threshold is null)
        {
            threshold = Threshold.Define(Guid.CreateVersion7(), programme, metric, rule, lower, upper, windowDays, consecutiveRequired, now);
            Db.Thresholds.Add(threshold);
        }
        else
        {
            threshold.Redefine(rule, lower, upper, windowDays, consecutiveRequired, now);
        }

        await Db.SaveChangesAsync(cancellationToken);
        return threshold;
    }

    private async Task<Alert?> EvaluateAsync(Reading reading, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var enrolments = await Db.Enrolments.Where(e => e.PatientId == reading.PatientId).ToDictionaryAsync(e => e.Programme, cancellationToken);
        var programmes = enrolments.Keys.ToArray();
        var metrics = reading.Observations.Select(o => o.Metric).ToArray();
        var thresholds = await Db.Thresholds
            .Where(t => programmes.Contains(t.Programme) && metrics.Contains(t.Metric))
            .ToListAsync(cancellationToken);
        // The reading's own observation order decides which breach is reported: systolic before diastolic.
        thresholds = thresholds.OrderBy(t => Array.IndexOf(metrics, t.Metric)).ThenBy(t => t.Programme).ToList();
        if (thresholds.Count == 0)
        {
            return null;
        }

        var earlier = await Db.Readings
            .Where(r => r.PatientId == reading.PatientId && r.Kind == reading.Kind && r.RecordedAt <= reading.RecordedAt && r.Id != reading.Id)
            .OrderByDescending(r => r.RecordedAt)
            .Take(HistoryDepth)
            .ToListAsync(cancellationToken);
        var history = earlier.Append(reading).OrderBy(r => r.RecordedAt).ToList();

        var breach = thresholds
            .Select(t => (Threshold: t, Observed: reading.Observations.Single(o => o.Metric == t.Metric).Value,
                Breached: t.IsBreachedBy(history.Select(r => (r.RecordedAt, r.Observations.Single(o => o.Metric == t.Metric).Value)).ToList())))
            .FirstOrDefault(x => x.Breached);
        if (breach.Threshold is null)
        {
            return null;
        }

        var open = await Db.Alerts.Include(a => a.Readings)
            .SingleOrDefaultAsync(a => a.PatientId == reading.PatientId && a.Kind == reading.Kind && a.Status != AlertStatus.Closed, cancellationToken);
        if (open is not null)
        {
            open.Attach(reading, breach.Threshold, breach.Observed);
            return open;
        }

        var tier = enrolments[breach.Threshold.Programme].Tier;
        var alert = Alert.Raise(Guid.CreateVersion7(), reading, breach.Threshold, breach.Observed, tier, now);
        Db.Alerts.Add(alert);
        await outbox.PublishAsync(new AlertRaised(alert.Id, alert.PatientId, alert.Kind, alert.ThresholdId, alert.ReadingId, tier));
        return alert;
    }
}
