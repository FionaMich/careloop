using CareLoop.EpicIntegration.Domain;
using Hl7.Fhir.Model;
using Task = System.Threading.Tasks.Task;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>Unit tests of the care-gap rules: pure, no Docker, a frozen clock and a fake terminology server.</summary>
public sealed class CareGapRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string PatientId = "eSynRuth01";

    [Fact]
    public async Task hypertension_with_no_blood_pressure_in_ninety_days_raises_one_gap()
    {
        var result = await Find(Hypertension(), [BloodPressure(Now.AddDays(-91))]);

        var gap = Assert.Single(result.Gaps);
        Assert.Equal("htn-bp", gap.Rule.Id);
        Assert.Equal(Now.AddDays(-91), gap.LastMeasuredAt);
        Assert.False(result.TerminologyFellBack);
    }

    [Fact]
    public async Task hypertension_with_a_blood_pressure_inside_the_window_raises_nothing()
    {
        var result = await Find(Hypertension(), [BloodPressure(Now.AddDays(-89))]);

        Assert.Empty(result.Gaps);
    }

    [Fact]
    public async Task each_programme_rule_checks_its_own_measurement()
    {
        var result = await Find([Snomed("73211009"), Snomed("84114007")], [BloodPressure(Now.AddDays(-1))]);

        Assert.Equal(["dm-hba1c", "hf-weight"], result.Gaps.Select(g => g.Rule.Id).Order());
        Assert.All(result.Gaps, g => Assert.Null(g.LastMeasuredAt));
    }

    [Fact]
    public async Task a_descendant_snomed_concept_matches_through_the_terminology_server()
    {
        // 59621000 Essential hypertension is a kind of 38341003 Hypertensive disorder.
        var terminology = new FakeTerminology { ["59621000"] = ["38341003"] };

        var result = await Find([Snomed("59621000")], [], terminology);

        Assert.Equal("htn-bp", Assert.Single(result.Gaps).Rule.Id);
    }

    [Fact]
    public async Task a_concept_the_terminology_server_says_is_unrelated_raises_nothing()
    {
        var result = await Find([Snomed("22298006")], [], new FakeTerminology());

        Assert.Empty(result.Gaps);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_004_when_the_terminology_server_is_down_root_codes_and_icd10_still_match_and_the_fallback_is_reported()
    {
        var down = new FakeTerminology { Down = true };

        var result = await Find([Snomed("38341003"), Icd10("E11.9"), Snomed("59621000")], [], down);

        Assert.Equal(["dm-hba1c", "htn-bp"], result.Gaps.Select(g => g.Rule.Id).Order());
        Assert.True(result.TerminologyFellBack);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_005_a_deceased_patient_gets_no_care_gap_cards()
    {
        var deceased = Patient();
        deceased.Deceased = new FhirDateTime(Now.AddDays(-3));

        var result = await CareGaps.FindAsync(deceased, Hypertension(), [], CareGaps.Rules, new FakeTerminology(), Now, TestContext.Current.CancellationToken);

        Assert.Empty(result.Gaps);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_006_entered_in_error_and_future_dated_readings_do_not_count_as_measured()
    {
        var wrong = BloodPressure(Now.AddDays(-2));
        wrong.Status = ObservationStatus.EnteredInError;
        var future = BloodPressure(Now.AddDays(30));

        var result = await Find(Hypertension(), [wrong, future]);

        var gap = Assert.Single(result.Gaps);
        Assert.Null(gap.LastMeasuredAt);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_008_a_resolved_or_refuted_condition_raises_nothing()
    {
        var resolved = Snomed("38341003");
        resolved.ClinicalStatus = Status("http://terminology.hl7.org/CodeSystem/condition-clinical", "resolved");
        var refuted = Snomed("73211009");
        refuted.VerificationStatus = Status("http://terminology.hl7.org/CodeSystem/condition-ver-status", "refuted");

        var result = await Find([resolved, refuted], []);

        Assert.Empty(result.Gaps);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_009_resources_about_another_patient_are_ignored()
    {
        var otherPatients = Hypertension();
        otherPatients[0].Subject = new ResourceReference("Patient/eSynSomeoneElse");

        var result = await Find(otherPatients, []);

        Assert.Empty(result.Gaps);
    }

    [Fact]
    public void every_card_summary_fits_the_cds_hooks_140_character_limit()
    {
        Assert.All(CareGaps.Rules, rule => Assert.True(rule.Summary.Length < 140, rule.Id));
    }

    private static Task<CareGapResult> Find(IReadOnlyList<Condition> conditions, IReadOnlyList<Observation> observations, FakeTerminology? terminology = null) =>
        CareGaps.FindAsync(Patient(), conditions, observations, CareGaps.Rules, terminology ?? new FakeTerminology(), Now, TestContext.Current.CancellationToken);

    private static Patient Patient() => new() { Id = PatientId };

    private static List<Condition> Hypertension() => [Snomed("38341003")];

    private static Condition Snomed(string code) => Condition("http://snomed.info/sct", code);

    private static Condition Icd10(string code) => Condition("http://hl7.org/fhir/sid/icd-10-cm", code);

    private static Condition Condition(string system, string code) => new()
    {
        Subject = new ResourceReference($"Patient/{PatientId}"),
        ClinicalStatus = Status("http://terminology.hl7.org/CodeSystem/condition-clinical", "active"),
        Code = new CodeableConcept(system, code),
    };

    private static CodeableConcept Status(string system, string code) => new(system, code);

    private static Observation BloodPressure(DateTimeOffset at) => new()
    {
        Subject = new ResourceReference($"Patient/{PatientId}"),
        Status = ObservationStatus.Final,
        Code = new CodeableConcept("http://loinc.org", "85354-9"),
        Effective = new FhirDateTime(at),
    };
}

/// <summary>Answers subsumption from a map of concept to ancestors; <see cref="Down"/> makes every call unavailable.</summary>
public sealed class FakeTerminology : Dictionary<string, string[]>, ITerminology
{
    public bool Down { get; init; }

    public Task<bool?> IsAAsync(string conceptId, string ancestorId, CancellationToken cancellationToken) =>
        Task.FromResult<bool?>(Down ? null : TryGetValue(conceptId, out var ancestors) && ancestors.Contains(ancestorId));
}
