using CareLoop.CareRecord.Domain;
using CareLoop.Platform;

namespace CareLoop.CareRecord.Tests.Domain;

public sealed class PatientRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    private static Patient NewPatient(DateTimeOffset? deceasedAt = null)
    {
        Assert.True(Mrn.TryParse("SYN-9001", out var mrn));
        return Patient.Register(Guid.NewGuid(), mrn, "Test", "Person", new DateOnly(1960, 1, 1), Sex.Unknown, email: null, deceasedAt);
    }

    private static Dose Dose(string text)
    {
        Assert.True(CareLoop.CareRecord.Domain.Dose.TryParse(text, out var dose));
        return dose;
    }

    [Fact]
    public void Enrolling_a_living_patient_records_the_programme_and_tier()
    {
        var patient = NewPatient();

        var enrolment = patient.Enrol(Programme.Diabetes, Tier.Low, Now);

        Assert.Equal((Programme.Diabetes, Tier.Low, Now), (enrolment.Programme, enrolment.Tier, enrolment.EnrolledAt));
        Assert.Single(patient.Enrolments);
    }

    [Fact]
    public void Refuses_to_enrol_a_deceased_patient()
    {
        var patient = NewPatient(deceasedAt: Now.AddDays(-3));

        var refusal = Assert.Throws<DomainRuleViolation>(() => patient.Enrol(Programme.Hypertension, Tier.High, Now));

        Assert.Equal("patient-deceased", refusal.Code);
        Assert.Empty(patient.Enrolments);
    }

    [Fact]
    public void Refuses_a_second_enrolment_in_the_same_programme()
    {
        var patient = NewPatient();
        patient.Enrol(Programme.HeartFailure, Tier.Medium, Now);

        var refusal = Assert.Throws<DomainRuleViolation>(() => patient.Enrol(Programme.HeartFailure, Tier.High, Now));

        Assert.Equal("already-enrolled", refusal.Code);
    }

    [Fact]
    public void Refuses_to_prescribe_for_a_deceased_patient()
    {
        var patient = NewPatient(deceasedAt: Now.AddDays(-1));

        var refusal = Assert.Throws<DomainRuleViolation>(() =>
            patient.Prescribe(Guid.NewGuid(), "Amlodipine", Dose("5 mg"), Schedule.Fixed([new TimeOnly(8, 0)])));

        Assert.Equal("patient-deceased", refusal.Code);
    }

    [Theory]
    [InlineData("Warfarin")]
    [InlineData("warfarin sodium")]
    [InlineData("WARFARIN")]
    public void Warfarin_is_high_risk_whatever_its_case_or_salt(string name)
    {
        var medicine = NewPatient().Prescribe(Guid.NewGuid(), name, Dose("5 mg"), Schedule.Fixed([new TimeOnly(18, 0)]));

        Assert.True(medicine.HighRisk);
    }

    [Fact]
    public void Any_tapering_dose_is_high_risk()
    {
        var medicine = NewPatient().Prescribe(Guid.NewGuid(), "Prednisolone", Dose("20 mg"), Schedule.Tapering([new TimeOnly(8, 0)]));

        Assert.True(medicine.HighRisk);
    }

    [Fact]
    public void An_ordinary_fixed_schedule_medicine_is_not_high_risk()
    {
        var medicine = NewPatient().Prescribe(Guid.NewGuid(), "Metformin", Dose("500 mg"), Schedule.Fixed([new TimeOnly(8, 0), new TimeOnly(20, 0)]));

        Assert.False(medicine.HighRisk);
    }

    [Fact]
    public void A_schedule_taken_at_set_times_needs_at_least_one_time_and_no_duplicates()
    {
        Assert.Throws<ArgumentException>(() => Schedule.Fixed([]));
        Assert.Throws<ArgumentException>(() => Schedule.Tapering([new TimeOnly(8, 0), new TimeOnly(8, 0)]));
        Assert.Empty(Schedule.AsNeeded().TimesOfDay);
    }
}
