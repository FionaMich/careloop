using System.Security.Cryptography;
using System.Text;

namespace CareLoop.Platform;

/// <summary>One synthetic cohort patient. MRNs start SYN-C so every screen and export shows the record is synthetic.</summary>
public sealed record CohortMember(
    int Index, Guid PatientId, string Mrn, string GivenName, string FamilyName, DateOnly BirthDate, string Sex, string? Programme, string Tier);

/// <summary>
/// A thousand synthetic patients for the journey chart and demos, the same in every service: care-record registers and
/// enrols them, care-coordination backfills a year of their cases. Each member is drawn from its own seed, so member n
/// never changes when the cohort grows. Names come from short fixed lists and belong to no one.
/// </summary>
public static class SyntheticCohort
{
    public const int Size = 1000;

    private static readonly string[] Given =
        ["Achieng", "Brian", "Chloe", "Dev", "Esi", "Farid", "Hana", "Ian", "Jomo", "Kara", "Liam", "Mei", "Nadia", "Omar", "Priya", "Quinn", "Rosa", "Sam", "Tomas", "Uma", "Viktor", "Wanjiku", "Yusuf", "Zara"];

    private static readonly string[] Family =
        ["Abara", "Bennett", "Castillo", "Dlamini", "Eriksen", "Fofana", "Garcia", "Hughes", "Ito", "Juma", "Kowalski", "Larsen", "Mensah", "Nguyen", "Okoro", "Patel", "Quist", "Reyes", "Silva", "Tanaka", "Usman", "Varga", "Waweru", "Yildiz"];

    public static IEnumerable<CohortMember> Members => Enumerable.Range(1, Size).Select(Member);

    public static CohortMember Member(int index)
    {
        var random = RandomFor(index, "member");
        // Programme mix of a chronic-care list: hypertension most common, heart failure least; 4% registered but not enrolled.
        var roll = random.NextDouble();
        var programme = roll < 0.04 ? null : roll < 0.48 ? "Hypertension" : roll < 0.80 ? "Diabetes" : "HeartFailure";
        var tierRoll = random.NextDouble() + (programme == "HeartFailure" ? 0.25 : 0);
        var tier = tierRoll < 0.5 ? "Low" : tierRoll < 0.83 ? "Medium" : "High";
        var age = 35 + (int)(random.NextDouble() * random.NextDouble() * 55) + (programme == "HeartFailure" ? 10 : 0);
        var birthDate = new DateOnly(2026, 12, 9).AddYears(-age).AddDays(-random.Next(0, 365));
        return new CohortMember(
            index,
            PatientId(index),
            $"SYN-C{index:D4}",
            Given[random.Next(Given.Length)],
            Family[random.Next(Family.Length)],
            birthDate,
            random.Next(2) == 0 ? "Female" : "Male",
            programme,
            tier);
    }

    /// <summary>A seeded generator per member and purpose, so services draw independent streams that never drift apart.</summary>
    public static Random RandomFor(int index, string purpose) =>
        new(BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes($"careloop-cohort:{purpose}:{index}")), 0));

    private static Guid PatientId(int index)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"careloop-cohort:patient:{index}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}
