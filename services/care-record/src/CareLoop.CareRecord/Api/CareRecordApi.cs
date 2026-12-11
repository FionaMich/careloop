using System.Net.Mail;
using CareLoop.CareRecord.Domain;
using CareLoop.CareRecord.Infrastructure;
using CareLoop.Platform.Logging;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareRecord.Api;

public static class CareRecordApi
{
    private const int MaxListed = 100;

    public static RouteGroupBuilder MapCareRecordApi(this RouteGroupBuilder v1)
    {
        var patients = v1.MapGroup("/patients").WithTags("Patients").ProducesProblem(StatusCodes.Status409Conflict);
        patients.MapPost("/", Register);
        patients.MapGet("/", List);
        // Search by MRN is a POST so the MRN, which is patient data, never appears in a URL or an access log.
        patients.MapPost("/_search", Search);
        patients.MapGet("/{id:guid}", Get);
        patients.MapPost("/{id:guid}/enrolments", Enrol);
        patients.MapGet("/{id:guid}/medicines", ListMedicines);
        patients.MapPost("/{id:guid}/medicines", Prescribe);
        patients.MapReviewApi();
        return v1;
    }

    private static async Task<Results<Created<PatientResponse>, ValidationProblem>> Register(
        RegisterPatientRequest request, CareRecordCommands commands, TimeProvider clock, ILogger<CareRecordCommands> logger, CancellationToken ct)
    {
        if (!request.TryToCommand(clock.GetUtcNow(), out var command, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var patient = await commands.RegisterAsync(command, ct);
        using (logger.BeginPatientScope(patient.Id))
        {
            logger.LogInformation("Patient registered");
        }

        return TypedResults.Created($"/v1/patients/{patient.Id}", PatientResponse.From(patient));
    }

    private static async Task<Ok<PatientResponse[]>> List(CareRecordDb db, CancellationToken ct) =>
        TypedResults.Ok((await db.Patients.AsNoTracking().Include(p => p.Enrolments).OrderBy(p => p.FamilyName).ThenBy(p => p.Id).Take(MaxListed).ToListAsync(ct))
            .Select(PatientResponse.From).ToArray());

    private static async Task<Results<Ok<PatientResponse[]>, ValidationProblem>> Search(FindPatientRequest request, CareRecordDb db, CancellationToken ct)
    {
        if (!Mrn.TryParse(request.Mrn, out var mrn))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["mrn"] = [RegisterPatientRequest.MrnRule] });
        }

        var found = await db.Patients.AsNoTracking().Include(p => p.Enrolments).Where(p => p.Mrn == mrn).ToListAsync(ct);
        return TypedResults.Ok(found.Select(PatientResponse.From).ToArray());
    }

    private static async Task<Results<Ok<PatientResponse>, NotFound>> Get(Guid id, CareRecordDb db, CancellationToken ct) =>
        await db.Patients.AsNoTracking().Include(p => p.Enrolments).SingleOrDefaultAsync(p => p.Id == id, ct) is { } patient
            ? TypedResults.Ok(PatientResponse.From(patient))
            : TypedResults.NotFound();

    private static async Task<Results<Created<EnrolmentResponse>, NotFound, ValidationProblem>> Enrol(
        Guid id, EnrolRequest request, CareRecordCommands commands, CancellationToken ct)
    {
        if (request is not { Programme: { } programme, Tier: { } tier })
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["programme"] = ["Give both programme and tier."] });
        }

        return await commands.EnrolAsync(id, programme, tier, ct) is { } enrolment
            ? TypedResults.Created($"/v1/patients/{id}", EnrolmentResponse.From(enrolment))
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<MedicineResponse[]>, NotFound>> ListMedicines(Guid id, CareRecordDb db, CancellationToken ct)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == id, ct))
        {
            return TypedResults.NotFound();
        }

        var medicines = await db.Medicines.AsNoTracking().Where(m => m.PatientId == id).OrderBy(m => m.Name).ToListAsync(ct);
        return TypedResults.Ok(medicines.Select(MedicineResponse.From).ToArray());
    }

    private static async Task<Results<Created<MedicineResponse>, NotFound, ValidationProblem>> Prescribe(
        Guid id, PrescribeRequest request, CareRecordCommands commands, CancellationToken ct)
    {
        if (!request.TryToCommand(out var command, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        return await commands.PrescribeAsync(id, command, ct) is { } medicine
            ? TypedResults.Created($"/v1/patients/{id}/medicines", MedicineResponse.From(medicine))
            : TypedResults.NotFound();
    }
}

public sealed record RegisterPatientRequest(string? Mrn, string? GivenName, string? FamilyName, DateOnly? BirthDate, Sex? Sex, string? Email, DateTimeOffset? DeceasedAt)
{
    public const string MrnRule = "Use 3 to 32 letters, digits or inner hyphens.";
    private const int MaxNameLength = 100;
    private static readonly DateOnly Earliest = new(1900, 1, 1);

    // Named TryToCommand on purpose: minimal APIs treat a method called TryParse as a route-binding hook.
    public bool TryToCommand(DateTimeOffset now, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out NewPatient? command, out Dictionary<string, string[]> errors)
    {
        errors = [];
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var given = GivenName?.Trim();
        var family = FamilyName?.Trim();
        var email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim();

        Require(errors, "mrn", Domain.Mrn.TryParse(Mrn, out var mrn), MrnRule);
        Require(errors, "givenName", given is { Length: > 0 and <= MaxNameLength }, "Give a name of up to 100 characters.");
        Require(errors, "familyName", family is { Length: > 0 and <= MaxNameLength }, "Give a name of up to 100 characters.");
        Require(errors, "birthDate", BirthDate is { } birth && birth >= Earliest && birth <= today, "Give a birth date between 1900 and today.");
        Require(errors, "sex", Sex is not null, "Give Female, Male, Other or Unknown.");
        Require(errors, "email", email is null || (email.Length <= 254 && MailAddress.TryCreate(email, out _)), "Give a valid email address or leave it out.");
        Require(errors, "deceasedAt", DeceasedAt is null || (DeceasedAt <= now && DateOnly.FromDateTime(DeceasedAt.Value.UtcDateTime) >= BirthDate), "A date of death must be after birth and not in the future.");

        command = errors.Count == 0 ? new NewPatient(Guid.CreateVersion7(), mrn, given!, family!, BirthDate!.Value, Sex!.Value, email, DeceasedAt) : null;
        return command is not null;
    }

    internal static void Require(Dictionary<string, string[]> errors, string field, bool valid, string message)
    {
        if (!valid)
        {
            errors[field] = [message];
        }
    }
}

public sealed record FindPatientRequest(string? Mrn);

public sealed record EnrolRequest(Programme? Programme, Tier? Tier);

public sealed record PrescribeRequest(string? Name, string? Dose, ScheduleKind? Schedule, TimeOnly[]? TimesOfDay)
{
    public bool TryToCommand([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out NewMedicine? command, out Dictionary<string, string[]> errors)
    {
        errors = [];
        var name = Name?.Trim();
        RegisterPatientRequest.Require(errors, "name", name is { Length: > 0 and <= 200 }, "Give the medicine name, up to 200 characters.");
        RegisterPatientRequest.Require(errors, "dose", Domain.Dose.TryParse(Dose, out var dose), "Give an amount and a unit, for example \"5 mg\" or \"2 puffs\".");
        Schedule? schedule = null;
        string? scheduleError = "Give Fixed, AsNeeded or Tapering.";
        RegisterPatientRequest.Require(errors, "schedule", Schedule is { } kind && Domain.Schedule.TryCreate(kind, TimesOfDay, out schedule, out scheduleError), scheduleError ?? "");

        command = errors.Count == 0 ? new NewMedicine(Guid.CreateVersion7(), name!, dose!, schedule!) : null;
        return command is not null;
    }
}

public sealed record EnrolmentResponse(Guid Id, Programme Programme, Tier Tier, DateTimeOffset EnrolledAt)
{
    public static EnrolmentResponse From(ProgrammeEnrolment e) => new(e.Id, e.Programme, e.Tier, e.EnrolledAt);
}

public sealed record PatientResponse(
    Guid Id, string Mrn, string GivenName, string FamilyName, DateOnly BirthDate, Sex Sex, string? Email, DateTimeOffset? DeceasedAt, IReadOnlyList<EnrolmentResponse> Enrolments)
{
    public static PatientResponse From(Patient p) =>
        new(p.Id, p.Mrn.Value, p.GivenName, p.FamilyName, p.BirthDate, p.Sex, p.Email, p.DeceasedAt, p.Enrolments.Select(EnrolmentResponse.From).ToArray());
}

public sealed record MedicineResponse(Guid Id, Guid PatientId, string Name, string Dose, ScheduleKind Schedule, IReadOnlyList<TimeOnly> TimesOfDay, bool HighRisk)
{
    public static MedicineResponse From(Medicine m) => new(m.Id, m.PatientId, m.Name, m.Dose.ToString(), m.ScheduleKind, m.TimesOfDay, m.HighRisk);
}
