using CareLoop.Platform;

namespace CareLoop.CareRecord.Domain;

public sealed class Patient
{
    private readonly List<ProgrammeEnrolment> enrolments = [];

    private Patient()
    {
    }

    public Guid Id { get; private set; }

    public Mrn Mrn { get; private set; }

    public string GivenName { get; private set; } = "";

    public string FamilyName { get; private set; } = "";

    public DateOnly BirthDate { get; private set; }

    public Sex Sex { get; private set; }

    public string? Email { get; private set; }

    public DateTimeOffset? DeceasedAt { get; private set; }

    public IReadOnlyList<ProgrammeEnrolment> Enrolments => enrolments;

    public static Patient Register(Guid id, Mrn mrn, string givenName, string familyName, DateOnly birthDate, Sex sex, string? email, DateTimeOffset? deceasedAt) =>
        new()
        {
            Id = id,
            Mrn = mrn,
            GivenName = givenName,
            FamilyName = familyName,
            BirthDate = birthDate,
            Sex = sex,
            Email = email,
            DeceasedAt = deceasedAt,
        };

    public ProgrammeEnrolment Enrol(Programme programme, Tier tier, DateTimeOffset now)
    {
        EnsureAlive();
        if (enrolments.Any(e => e.Programme == programme))
        {
            throw new DomainRuleViolation("already-enrolled", $"The patient is already enrolled in the {programme} programme.");
        }

        var enrolment = new ProgrammeEnrolment(Guid.CreateVersion7(), Id, programme, tier, now);
        enrolments.Add(enrolment);
        return enrolment;
    }

    public Medicine Prescribe(Guid medicineId, string name, Dose dose, Schedule schedule)
    {
        EnsureAlive();
        return new Medicine(medicineId, Id, name, dose, schedule);
    }

    // Reminders and programme outreach would reach a deceased patient's family; both are refused at the source.
    private void EnsureAlive()
    {
        if (DeceasedAt is not null)
        {
            throw new DomainRuleViolation("patient-deceased", "The patient is recorded as deceased.");
        }
    }
}

public sealed record ProgrammeEnrolment(Guid Id, Guid PatientId, Programme Programme, Tier Tier, DateTimeOffset EnrolledAt);

public sealed class Medicine
{
    private Medicine()
    {
    }

    internal Medicine(Guid id, Guid patientId, string name, Dose dose, Schedule schedule)
    {
        Id = id;
        PatientId = patientId;
        Name = name;
        DoseAmount = dose.Amount;
        DoseUnit = dose.Unit;
        ScheduleKind = schedule.Kind;
        TimesOfDay = [.. schedule.TimesOfDay];
        HighRisk = HighRiskRules.Applies(name, schedule);
    }

    public Guid Id { get; private set; }

    public Guid PatientId { get; private set; }

    public string Name { get; private set; } = "";

    public decimal DoseAmount { get; private set; }

    public DoseUnit DoseUnit { get; private set; }

    public ScheduleKind ScheduleKind { get; private set; }

    public TimeOnly[] TimesOfDay { get; private set; } = [];

    /// <summary>High-risk medicines are never handled by automation alone; questions about them go to a person.</summary>
    public bool HighRisk { get; private set; }

    public Dose Dose => new(DoseAmount, DoseUnit);
}

/// <summary>The rule table that marks a medicine high risk. Add a row; never add a branch elsewhere.</summary>
public static class HighRiskRules
{
    private static readonly (string Rule, Func<string, Schedule, bool> Applies)[] Rules =
    [
        ("warfarin: narrow therapeutic range, needs INR monitoring", (name, _) => NameMentions(name, "warfarin")),
        ("any tapering dose: the amount changes day by day", (_, schedule) => schedule.Kind == ScheduleKind.Tapering),
    ];

    public static bool Applies(string name, Schedule schedule) => Rules.Any(r => r.Applies(name, schedule));

    private static bool NameMentions(string name, string word) =>
        name.Split([' ', '-', '/', '(', ')', ','], StringSplitOptions.RemoveEmptyEntries)
            .Any(token => token.Equals(word, StringComparison.OrdinalIgnoreCase));
}
