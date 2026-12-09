using CareLoop.Readings.Domain;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Readings.Infrastructure;

/// <summary>
/// Fourteen days of synthetic readings for the named personas, recorded through the same command the API uses.
/// Deterministic (seed 20261209) and safe to rerun: reading ids are fixed, so a rerun records nothing twice.
/// Alerts open only for patients whose PatientEnrolled.v1 has already arrived, so seed care-record first.
/// </summary>
public sealed class Seeder(ReadingCommands commands, ReadingsDb db, ILogger<Seeder> logger)
{
    public const int Seed = 20261209;

    private static readonly DateTimeOffset FirstDay = new(2026, 11, 26, 8, 0, 0, TimeSpan.FromHours(-5));

    // care-record's Seeder draws, from Random(20261209), one patient id then one id per medicine, persona by persona.
    // Drawing in the same order gives the same patient ids, so seeded readings belong to the patients it enrols.
    private static readonly (string Persona, int Medicines)[] CareRecordDrawOrder =
        [("ruth", 2), ("daniel", 1), ("amina", 1), ("grace-1", 0), ("grace-2", 0), ("canary", 0)];

    public static IReadOnlyDictionary<string, Guid> PatientIds { get; } = DrawPatientIds();

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var random = new Random(Seed);
        var readings = Ruth(random).Concat(Daniel(random)).Concat(Amina(random)).Concat(Canary(random)).ToList();
        foreach (var reading in readings)
        {
            await commands.RecordAsync(reading, cancellationToken);
        }

        foreach (var patientId in readings.Select(r => r.PatientId).Distinct())
        {
            if (!await db.Enrolments.AnyAsync(e => e.PatientId == patientId, cancellationToken))
            {
                logger.LogWarning("Seeded readings for unenrolled patient {PatientId}; no alerts were evaluated", patientId);
            }
        }

        logger.LogInformation("Synthetic readings present: {Count}", readings.Count);
    }

    // Heart failure: weight creeping up 0.3 kg a day, then a 2.4 kg jump on the last day; one fast heart rate on day 9.
    private static IEnumerable<NewReading> Ruth(Random random)
    {
        var patient = PatientIds["ruth"];
        for (var day = 0; day < 14; day++)
        {
            var weight = 72.0m + (0.3m * Math.Min(day, 12)) + Noise(random, 0.1m) + (day == 13 ? 2.4m : 0m);
            yield return New(random, patient, Measurement.Single(ReadingKind.Weight, decimal.Round(weight, 1)), day, 7);
            var heartRate = day == 9 ? 128 : random.Next(68, 81);
            yield return New(random, patient, Measurement.Single(ReadingKind.HeartRate, heartRate), day, 7.5);
        }
    }

    // Hypertension: normal blood pressure except days 9 to 11, which are above 140/90.
    private static IEnumerable<NewReading> Daniel(Random random)
    {
        var patient = PatientIds["daniel"];
        int[][] high = [[148, 94], [152, 96], [146, 92]];
        for (var day = 0; day < 14; day++)
        {
            var (systolic, diastolic) = day is >= 9 and <= 11
                ? (high[day - 9][0], high[day - 9][1])
                : (random.Next(126, 137), random.Next(78, 87));
            yield return New(random, patient, Measurement.BloodPressure(systolic, diastolic), day, 8);
        }
    }

    // Diabetes: glucose twice a day within range, one low morning on day 6.
    private static IEnumerable<NewReading> Amina(Random random)
    {
        var patient = PatientIds["amina"];
        for (var day = 0; day < 14; day++)
        {
            foreach (var hour in new[] { 7.0, 19.0 })
            {
                var glucose = day == 6 && hour < 12 ? 3.2m : decimal.Round(5.0m + (decimal)random.NextDouble() * 3.0m, 1);
                yield return New(random, patient, Measurement.Single(ReadingKind.Glucose, glucose), day, hour);
            }
        }
    }

    // The canary patient: normal blood pressure, so the log and leak tests have its readings to look for.
    private static IEnumerable<NewReading> Canary(Random random)
    {
        var patient = PatientIds["canary"];
        for (var day = 0; day < 14; day++)
        {
            yield return New(random, patient, Measurement.BloodPressure(random.Next(118, 131), random.Next(74, 83)), day, 9);
        }
    }

    private static NewReading New(Random random, Guid patientId, Measurement measurement, int day, double hour) =>
        new(NextGuid(random), patientId, measurement, FirstDay.AddDays(day).AddHours(hour - 8), ReadingSource.Home);

    private static decimal Noise(Random random, decimal amplitude) => ((decimal)random.NextDouble() * 2 - 1) * amplitude;

    private static Dictionary<string, Guid> DrawPatientIds()
    {
        var random = new Random(Seed);
        var ids = new Dictionary<string, Guid>();
        foreach (var (persona, medicines) in CareRecordDrawOrder)
        {
            ids[persona] = NextGuid(random);
            for (var i = 0; i < medicines; i++)
            {
                NextGuid(random);
            }
        }

        return ids;
    }

    private static Guid NextGuid(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
