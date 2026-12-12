using CareLoop.CareRecord.Domain;
using CareLoop.Platform;
using CareLoop.Platform.Logging;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareRecord.Infrastructure;

public sealed record PersonaMedicine(string Name, string Dose, Schedule Schedule);

/// <summary>A named synthetic patient used by every test and demo. MRNs starting SYN- mark the record as synthetic.</summary>
public sealed record Persona(
    string Mrn, string GivenName, string FamilyName, DateOnly BirthDate, Sex Sex, string? Email,
    (Programme Programme, Tier Tier)? Enrolment, IReadOnlyList<PersonaMedicine> Medicines);

/// <summary>
/// Loads the personas through the same commands the API uses, so they publish the same events. Safe to run
/// any number of times: ids come from a fixed seed and every step checks what already exists, so a run that
/// stopped halfway is completed by the next one.
/// </summary>
public sealed class Seeder(IServiceScopeFactory scopes, ILogger<Seeder> logger)
{
    public const int Seed = 20261209;

    // Ages are as of the seed date, 9 December 2026.
    public static readonly IReadOnlyList<Persona> Personas =
    [
        new("SYN-0001", "Ruth", "Wanjiru", new DateOnly(1954, 3, 14), Sex.Female, null, (Programme.HeartFailure, Tier.High),
            [new("Warfarin", "5 mg", Schedule.Fixed([new TimeOnly(18, 0)])), new("Furosemide", "40 mg", Schedule.Fixed([new TimeOnly(8, 0)]))]),
        new("SYN-0002", "Daniel", "Okafor", new DateOnly(1968, 7, 22), Sex.Male, null, (Programme.Hypertension, Tier.Medium),
            [new("Amlodipine", "5 mg", Schedule.Fixed([new TimeOnly(8, 0)]))]),
        new("SYN-0003", "Amina", "Hassan", new DateOnly(1981, 5, 2), Sex.Female, null, (Programme.Diabetes, Tier.Low),
            [new("Metformin", "500 mg", Schedule.Fixed([new TimeOnly(8, 0), new TimeOnly(20, 0)]))]),
        new("SYN-0004", "Grace", "Otieno", new DateOnly(2001, 9, 30), Sex.Female, null, null, []),
        new("SYN-0005", "Grace", "Otieno", new DateOnly(2001, 9, 30), Sex.Female, null, null, []),
        new(Canary.Mrn, Canary.GivenName, Canary.FamilyName, new DateOnly(1990, 1, 1), Sex.Unknown, Canary.Email, (Programme.Hypertension, Tier.Low), []),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var random = new Random(Seed);
        foreach (var persona in Personas)
        {
            // One scope per persona: a Wolverine outbox flushes once, so a shared one would drop every later persona's events.
            await using var scope = scopes.CreateAsyncScope();
            var commands = scope.ServiceProvider.GetRequiredService<CareRecordCommands>();
            var db = scope.ServiceProvider.GetRequiredService<CareRecordDb>();

            // Draw every id before checking state, so each persona keeps the same ids whatever already exists.
            var patientId = NextGuid(random);
            var medicineIds = persona.Medicines.Select(_ => NextGuid(random)).ToArray();
            var mrn = Mrn.Parse(persona.Mrn);

            if (!await db.Patients.AnyAsync(p => p.Mrn == mrn, cancellationToken))
            {
                await commands.RegisterAsync(new NewPatient(patientId, mrn, persona.GivenName, persona.FamilyName, persona.BirthDate, persona.Sex, persona.Email, null), cancellationToken);
            }

            if (persona.Enrolment is { } e && !await db.Enrolments.AnyAsync(x => x.PatientId == patientId && x.Programme == e.Programme, cancellationToken))
            {
                await commands.EnrolAsync(patientId, e.Programme, e.Tier, cancellationToken);
            }

            foreach (var (medicine, medicineId) in persona.Medicines.Zip(medicineIds))
            {
                if (!await db.Medicines.AnyAsync(m => m.Id == medicineId, cancellationToken))
                {
                    await commands.PrescribeAsync(patientId, new NewMedicine(medicineId, medicine.Name, Dose.Parse(medicine.Dose), medicine.Schedule), cancellationToken);
                }
            }
        }

        logger.LogInformation("Synthetic personas present: {Count}", Personas.Count);
    }

    /// <summary>Registers and enrols the synthetic cohort (no medicines), skipping members already present.</summary>
    public async Task SeedCohortAsync(CancellationToken cancellationToken)
    {
        var added = 0;
        foreach (var member in SyntheticCohort.Members)
        {
            // One scope per member, as for the personas: each member's events flush with its own outbox.
            await using var scope = scopes.CreateAsyncScope();
            var commands = scope.ServiceProvider.GetRequiredService<CareRecordCommands>();
            var db = scope.ServiceProvider.GetRequiredService<CareRecordDb>();
            var mrn = Mrn.Parse(member.Mrn);
            if (!await db.Patients.AnyAsync(p => p.Mrn == mrn, cancellationToken))
            {
                await commands.RegisterAsync(
                    new NewPatient(member.PatientId, mrn, member.GivenName, member.FamilyName, member.BirthDate, Enum.Parse<Sex>(member.Sex), null, null),
                    cancellationToken);
                added++;
            }

            if (member.Programme is { } programme
                && Enum.Parse<Programme>(programme) is var p
                && !await db.Enrolments.AnyAsync(x => x.PatientId == member.PatientId && x.Programme == p, cancellationToken))
            {
                await commands.EnrolAsync(member.PatientId, p, Enum.Parse<Tier>(member.Tier), cancellationToken);
            }
        }

        logger.LogInformation("Synthetic cohort present: {Count}, added {Added}", SyntheticCohort.Size, added);
    }

    private static Guid NextGuid(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
