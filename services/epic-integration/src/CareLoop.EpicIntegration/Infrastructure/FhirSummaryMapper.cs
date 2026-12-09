using CareLoop.EpicIntegration.Domain;
using Hl7.Fhir.Model;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>Pure mapping from Firely resources to the stored read model. Codes and measurements only.</summary>
public static class FhirSummaryMapper
{
    public static FhirSummary Map(Bundle conditions, Bundle medications, Bundle observations, Bundle allergies) => new(
        Resources<Condition>(conditions).Select(c => new ConditionSummary(c.Id ?? "", Coded(c.Code), FirstCode(c.ClinicalStatus), DateOf(c.Onset))).ToList(),
        Resources<MedicationRequest>(medications).Select(m => new MedicationSummary(
            m.Id ?? "", Coded(m.Medication as CodeableConcept) with { Display = (m.Medication as CodeableConcept)?.Text ?? Coded(m.Medication as CodeableConcept).Display ?? (m.Medication as ResourceReference)?.Display },
            m.Status?.ToString(), m.AuthoredOn, m.DosageInstruction.FirstOrDefault()?.Text)).ToList(),
        LatestVitals(Resources<Observation>(observations)),
        Resources<AllergyIntolerance>(allergies).Select(a => new AllergySummary(a.Id ?? "", Coded(a.Code), FirstCode(a.ClinicalStatus), a.Criticality?.ToString())).ToList());

    public static IEnumerable<T> Resources<T>(Bundle bundle)
        where T : Resource => bundle.Entry.Select(e => e.Resource).OfType<T>();

    private static IReadOnlyList<VitalSign> LatestVitals(IEnumerable<Observation> observations) => observations
        .Select(o => (Observation: o, Loinc: o.Code?.Coding.FirstOrDefault(c => FhirSummary.VitalCodes.ContainsKey(c.Code ?? ""))?.Code))
        .Where(x => x.Loinc is not null)
        .GroupBy(x => x.Loinc!)
        .Select(g => g.OrderByDescending(x => DateOf(x.Observation.Effective) ?? "").First())
        .Select(x => ToVital(x.Loinc!, x.Observation))
        .OrderBy(v => v.Name)
        .ToList();

    private static VitalSign ToVital(string loinc, Observation o)
    {
        var name = FhirSummary.VitalCodes[loinc];
        if (name == "BloodPressure")
        {
            var systolic = Component(o, FhirSummary.SystolicCode);
            var diastolic = Component(o, FhirSummary.DiastolicCode);
            return new VitalSign(loinc, name, null, systolic?.Value, diastolic?.Value, systolic?.Unit ?? diastolic?.Unit, DateOf(o.Effective));
        }

        var quantity = o.Value as Quantity;
        return new VitalSign(loinc, name, quantity?.Value, null, null, quantity?.Unit ?? quantity?.Code, DateOf(o.Effective));
    }

    private static Quantity? Component(Observation o, string code) =>
        o.Component.FirstOrDefault(c => c.Code?.Coding.Any(x => x.Code == code) == true)?.Value as Quantity;

    private static CodedItem Coded(CodeableConcept? concept)
    {
        var coding = concept?.Coding.FirstOrDefault();
        return new CodedItem(coding?.System, coding?.Code, concept?.Text ?? coding?.Display);
    }

    private static string? FirstCode(CodeableConcept? concept) => concept?.Coding.FirstOrDefault()?.Code;

    private static string? DateOf(DataType? value) => value switch
    {
        FhirDateTime d => d.Value,
        Period p => p.Start,
        Date d => d.Value,
        _ => null,
    };
}
