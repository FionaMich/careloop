using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CareLoop.CareRecord.Domain;

public enum Sex { Female, Male, Other, Unknown }

public enum Programme { Hypertension, Diabetes, HeartFailure }

public enum Tier { Low, Medium, High }

public enum DoseUnit { Mg, Mcg, G, Ml, Units, Tablet, Puff }

public enum ScheduleKind { Fixed, AsNeeded, Tapering }

/// <summary>Medical record number: 3 to 32 upper-case letters, digits and inner hyphens.</summary>
public readonly partial record struct Mrn
{
    private Mrn(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse([NotNullWhen(true)] string? text, out Mrn mrn)
    {
        var candidate = text?.Trim().ToUpperInvariant();
        if (candidate is null || !Shape().IsMatch(candidate))
        {
            mrn = default;
            return false;
        }

        mrn = new Mrn(candidate);
        return true;
    }

    // The value never appears in the message: an MRN is patient data.
    public static Mrn Parse(string text) => TryParse(text, out var mrn) ? mrn : throw new FormatException("Not a valid MRN.");

    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{1,30}[A-Z0-9]$")]
    private static partial Regex Shape();
}

public sealed partial record Dose
{
    private const decimal Max = 10_000m;

    private static readonly Dictionary<string, DoseUnit> UnitWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mg"] = DoseUnit.Mg, ["mcg"] = DoseUnit.Mcg, ["g"] = DoseUnit.G, ["ml"] = DoseUnit.Ml,
        ["unit"] = DoseUnit.Units, ["units"] = DoseUnit.Units, ["tablet"] = DoseUnit.Tablet, ["tablets"] = DoseUnit.Tablet,
        ["puff"] = DoseUnit.Puff, ["puffs"] = DoseUnit.Puff,
    };

    private static readonly Dictionary<DoseUnit, string> Symbols = new()
    {
        [DoseUnit.Mg] = "mg", [DoseUnit.Mcg] = "mcg", [DoseUnit.G] = "g", [DoseUnit.Ml] = "ml",
        [DoseUnit.Units] = "units", [DoseUnit.Tablet] = "tablet", [DoseUnit.Puff] = "puff",
    };

    public Dose(decimal amount, DoseUnit unit)
    {
        if (!IsValidAmount(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "A dose is more than 0, at most 10000 and has at most 3 decimal places.");
        }

        Amount = amount;
        Unit = unit;
    }

    public decimal Amount { get; }

    public DoseUnit Unit { get; }

    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out Dose? dose)
    {
        dose = null;
        var match = text is null ? null : Shape().Match(text);
        if (match is not { Success: true }
            || !decimal.TryParse(match.Groups["amount"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || !IsValidAmount(amount)
            || !UnitWords.TryGetValue(match.Groups["unit"].Value, out var unit))
        {
            return false;
        }

        dose = new Dose(amount, unit);
        return true;
    }

    public static Dose Parse(string text) => TryParse(text, out var dose) ? dose : throw new FormatException("Not a valid dose.");

    public override string ToString() => $"{Amount.ToString("0.###", CultureInfo.InvariantCulture)} {Symbols[Unit]}";

    private static bool IsValidAmount(decimal amount) => amount > 0 && amount <= Max && decimal.Round(amount, 3) == amount;

    [GeneratedRegex(@"^\s*(?<amount>\d{1,5}(\.\d{1,3})?)\s*(?<unit>[A-Za-z]+)\s*$")]
    private static partial Regex Shape();
}

/// <summary>When a medicine is taken. Fixed and tapering schedules name their times; as-needed has none.</summary>
public sealed record Schedule
{
    private const int MaxTimesPerDay = 6;

    private Schedule(ScheduleKind kind, TimeOnly[] timesOfDay)
    {
        Kind = kind;
        TimesOfDay = timesOfDay;
    }

    public ScheduleKind Kind { get; }

    public IReadOnlyList<TimeOnly> TimesOfDay { get; }

    public static Schedule Fixed(IReadOnlyCollection<TimeOnly> times) => Create(ScheduleKind.Fixed, times);

    public static Schedule Tapering(IReadOnlyCollection<TimeOnly> times) => Create(ScheduleKind.Tapering, times);

    public static Schedule AsNeeded() => new(ScheduleKind.AsNeeded, []);

    public static bool TryCreate(ScheduleKind kind, IReadOnlyCollection<TimeOnly>? times, [NotNullWhen(true)] out Schedule? schedule, [NotNullWhen(false)] out string? error)
    {
        times ??= [];
        error = kind switch
        {
            ScheduleKind.AsNeeded when times.Count > 0 => "An as-needed medicine has no set times.",
            ScheduleKind.AsNeeded => null,
            _ when times.Count is 0 or > MaxTimesPerDay => $"Give between 1 and {MaxTimesPerDay} times of day.",
            _ when times.Distinct().Count() != times.Count => "Each time of day may appear once.",
            _ => null,
        };
        schedule = error is null ? new Schedule(kind, times.Order().ToArray()) : null;
        return schedule is not null;
    }

    private static Schedule Create(ScheduleKind kind, IReadOnlyCollection<TimeOnly> times) =>
        TryCreate(kind, times, out var schedule, out var error) ? schedule : throw new ArgumentException(error, nameof(times));
}
