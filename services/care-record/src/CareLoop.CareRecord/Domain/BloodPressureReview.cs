using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace CareLoop.CareRecord.Domain;

/// <summary>One blood pressure taken during a chronic-care review, before it becomes an openEHR composition.</summary>
public sealed record BloodPressureReview(int Systolic, int Diastolic, DateTimeOffset MeasuredAt)
{
    // The template the composition is validated against; uploaded to EHRbase at start-up.
    public const string TemplateId = "Blood Pressure";
    public const string Archetype = "openEHR-EHR-OBSERVATION.blood_pressure.v2";
    private const string Event = "blood_pressure/blood_pressure/any_event:0";
    private static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);
    private static readonly DateTimeOffset Earliest = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Rejects readings no cuff can produce (EC-OEHR-001) and times in the future.</summary>
    public static bool TryCreate(
        int? systolic, int? diastolic, DateTimeOffset? measuredAt, DateTimeOffset now,
        [NotNullWhen(true)] out BloodPressureReview? review, out Dictionary<string, string[]> errors)
    {
        errors = [];
        if (systolic is not (>= 50 and <= 300))
        {
            errors["systolic"] = ["Give a systolic pressure between 50 and 300 mmHg."];
        }

        if (diastolic is not (>= 20 and <= 200))
        {
            errors["diastolic"] = ["Give a diastolic pressure between 20 and 200 mmHg."];
        }
        else if (systolic is { } s && diastolic >= s)
        {
            errors["diastolic"] = ["The diastolic pressure must be lower than the systolic pressure."];
        }

        if (measuredAt is not { } at || at > now + FutureTolerance || at < Earliest)
        {
            errors["measuredAt"] = ["Give the time it was measured, not in the future."];
        }

        review = errors.Count == 0 ? new BloodPressureReview(systolic!.Value, diastolic!.Value, measuredAt!.Value) : null;
        return review is not null;
    }

    /// <summary>
    /// The FLAT form EHRbase accepts for the template. Built here, from validated numbers only,
    /// so no caller can write an arbitrary openEHR path.
    /// </summary>
    public IReadOnlyDictionary<string, object> ToFlat(string territory) => new Dictionary<string, object>
    {
        ["ctx/language"] = "en",
        ["ctx/territory"] = territory,
        ["ctx/composer_name"] = "CareLoop care team (synthetic)",
        [$"{Event}/time"] = MeasuredAt.ToString("o", CultureInfo.InvariantCulture),
        [$"{Event}/systolic|magnitude"] = Systolic,
        [$"{Event}/systolic|unit"] = "mm[Hg]",
        [$"{Event}/diastolic|magnitude"] = Diastolic,
        [$"{Event}/diastolic|unit"] = "mm[Hg]",
    };

    /// <summary>The newest readings in one EHR. The EHR id is a parameter, never spliced into the text.</summary>
    public const string LatestQuery =
        "SELECT c/uid/value, o/data[at0001]/events[at0006]/time/value, " +
        "o/data[at0001]/events[at0006]/data[at0003]/items[at0004]/value/magnitude, " +
        "o/data[at0001]/events[at0006]/data[at0003]/items[at0005]/value/magnitude " +
        "FROM EHR e CONTAINS COMPOSITION c CONTAINS OBSERVATION o[" + Archetype + "] " +
        "WHERE e/ehr_id/value = $ehr_id " +
        "ORDER BY o/data[at0001]/events[at0006]/time/value DESC LIMIT 20";
}
