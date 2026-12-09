using System.Text.Json;
using CareLoop.EpicIntegration.Domain;
using CareLoop.EpicIntegration.Infrastructure;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>Parses the recorded fixtures with the same Firely options the service uses; no Docker, no network.</summary>
public sealed class FhirSummaryMapperTests
{
    private static readonly JsonSerializerOptions Fhir = new JsonSerializerOptions().ForFhir(ModelInfo.ModelInspector).UsingMode(DeserializationMode.Ostrich);

    private static Bundle Load(string name) =>
        JsonSerializer.Deserialize<Bundle>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "epic", name)).Replace("{{PATIENT}}", "eSynTest").Replace("{{BASE}}", "https://epic.invalid"), Fhir)!;

    private static readonly FhirSummary Summary = FhirSummaryMapper.Map(
        Load("synthetic-condition-bundle.json"), Load("synthetic-medicationrequest-bundle.json"),
        Load("synthetic-observation-bundle.json"), Load("synthetic-allergyintolerance-bundle.json"));

    [Fact]
    public void Keeps_problem_list_conditions_with_their_SNOMED_code_and_status()
    {
        var hypertension = Assert.Single(Summary.Conditions, c => c.Code.Code == "38341003");
        Assert.Equal(("http://snomed.info/sct", "Essential hypertension", "active", "2019-03-12"), (hypertension.Code.System, hypertension.Code.Display, hypertension.ClinicalStatus, hypertension.OnsetDate));
        Assert.Equal(2, Summary.Conditions.Count);
    }

    [Fact]
    public void Keeps_active_medication_requests_with_RxNorm_code_and_dosage_text()
    {
        var lisinopril = Assert.Single(Summary.Medications, m => m.Medication.Code == "314076");
        Assert.Equal(("lisinopril (ZESTRIL) 10 MG tablet", "Active", "Take 1 tablet (10 mg total) by mouth daily."), (lisinopril.Medication.Display, lisinopril.Status, lisinopril.Dosage));
    }

    [Fact]
    public void Takes_the_latest_observation_per_vital_sign_and_splits_blood_pressure_into_components()
    {
        var bp = Assert.Single(Summary.Vitals, v => v.Loinc == "85354-9");
        Assert.Equal((148m, 92m, "mm[Hg]", "2026-12-02T08:30:00Z"), (bp.Systolic, bp.Diastolic, bp.Unit, bp.EffectiveAt));
        Assert.Equal(82.4m, Assert.Single(Summary.Vitals, v => v.Name == "Weight").Value);
        Assert.Equal(131m, Assert.Single(Summary.Vitals, v => v.Loinc == "2339-0").Value);
        Assert.Equal(76m, Assert.Single(Summary.Vitals, v => v.Loinc == "8867-4").Value);
        Assert.Equal(4, Summary.Vitals.Count);
    }

    [Fact]
    public void Keeps_allergies_with_criticality()
    {
        var penicillin = Assert.Single(Summary.Allergies);
        Assert.Equal(("7980", "Penicillins", "active", "High"), (penicillin.Code.Code, penicillin.Code.Display, penicillin.ClinicalStatus, penicillin.Criticality));
    }

    [Fact]
    public void The_stored_payload_carries_no_name_birth_date_or_MRN()
    {
        var json = JsonSerializer.Serialize(Summary, EpicSync.PayloadJson);
        Assert.DoesNotContain("Sandboxpatient", json);
        Assert.DoesNotContain("1961-04-18", json);
        Assert.DoesNotContain("SYN-000123", json);
    }
}
