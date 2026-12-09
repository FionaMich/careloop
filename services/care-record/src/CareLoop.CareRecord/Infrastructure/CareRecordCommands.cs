using CareLoop.CareRecord.Api;
using CareLoop.CareRecord.Domain;
using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace CareLoop.CareRecord.Infrastructure;

public sealed record NewPatient(Guid Id, Mrn Mrn, string GivenName, string FamilyName, DateOnly BirthDate, Sex Sex, string? Email, DateTimeOffset? DeceasedAt);

public sealed record NewMedicine(Guid Id, string Name, Dose Dose, Schedule Schedule);

/// <summary>
/// Every change to the care record: load, apply the domain rule, then save the change and its event in one
/// transaction through the outbox, so an event is published if and only if the change committed.
/// </summary>
public sealed class CareRecordCommands(IDbContextOutbox<CareRecordDb> outbox, TimeProvider clock)
{
    private CareRecordDb Db => outbox.DbContext;

    public async Task<Patient> RegisterAsync(NewPatient command, CancellationToken cancellationToken)
    {
        if (await Db.Patients.AnyAsync(p => p.Mrn == command.Mrn, cancellationToken))
        {
            throw new DomainRuleViolation("mrn-taken", "A patient with this MRN is already registered.");
        }

        var patient = Patient.Register(command.Id, command.Mrn, command.GivenName, command.FamilyName, command.BirthDate, command.Sex, command.Email, command.DeceasedAt);
        Db.Patients.Add(patient);
        await outbox.PublishAsync(new PatientRegistered(patient.Id));
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        return patient;
    }

    public async Task<ProgrammeEnrolment?> EnrolAsync(Guid patientId, Programme programme, Tier tier, CancellationToken cancellationToken)
    {
        var patient = await Db.Patients.Include(p => p.Enrolments).SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken);
        if (patient is null)
        {
            return null;
        }

        var enrolment = patient.Enrol(programme, tier, clock.GetUtcNow());
        Db.Enrolments.Add(enrolment);
        await outbox.PublishAsync(new PatientEnrolled(patientId, enrolment.Id, programme, tier, enrolment.EnrolledAt));
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        return enrolment;
    }

    public async Task<Medicine?> PrescribeAsync(Guid patientId, NewMedicine command, CancellationToken cancellationToken)
    {
        var patient = await Db.Patients.SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken);
        if (patient is null)
        {
            return null;
        }

        var medicine = patient.Prescribe(command.Id, command.Name, command.Dose, command.Schedule);
        Db.Medicines.Add(medicine);
        await outbox.PublishAsync(new MedicinePrescribed(patientId, medicine.Id, medicine.HighRisk));
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        return medicine;
    }
}
