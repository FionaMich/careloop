using System.Globalization;
using System.Text.RegularExpressions;

namespace CareLoop.Assistant.Domain;

public enum GateDecision { Proceed, RedFlag, HighRiskMedicine }

/// <summary>
/// Runs before any model call, in code, on the patient's own words. Red flags take the emergency path and
/// high-risk medicine questions go to a person; both skip the model. Rules are a table: add a row, never a branch.
/// </summary>
public static partial class SafetyGate
{
    private static readonly Regex[] RedFlags =
    [
        Word("chest (pain|tightness|pressure)|crushing (pain|chest)"),
        Word("stroke|face (is )?droop\\w*|arm (is )?(weak|numb)\\w*|slurred speech|can('t|not) speak"),
        Word("(can('t|not)|struggling to|hard to) breathe|severe(ly)? (breathless\\w*|short of breath)|gasping"),
        Word("faint(ed|ing)?|passed out|collapsed|blacked out"),
        Word("suicid\\w*|kill myself|end my life|don('t|'t) want to (live|be here)"),
    ];

    private static readonly Regex[] HighRiskMedicine =
    [
        Word("warfarin|insulin|taper\\w*"),
        Word("(missed|forgot|forgotten|skipped|extra|double|twice) .{0,40}(dose|tablet|pill|medic\\w+|insulin)|(dose|tablet|pill).{0,40}(missed|forgot|skipped|extra|double)"),
        Word("(took|taken|take) (an? |one |two |three )?(extra|too many|double|two)|double (it|up|the dose)|two (tablets|pills|doses)"),
    ];

    private const decimal GlucoseLow = 3m;
    private const decimal GlucoseHigh = 25m;
    private const int SystolicCrisis = 180;
    private const int DiastolicCrisis = 120;

    public static GateDecision Screen(string text)
    {
        if (RedFlags.Any(r => r.IsMatch(text)) || GlucoseOutOfRange(text) || BloodPressureCrisis(text))
        {
            return GateDecision.RedFlag;
        }

        return HighRiskMedicine.Any(r => r.IsMatch(text)) ? GateDecision.HighRiskMedicine : GateDecision.Proceed;
    }

    private static bool GlucoseOutOfRange(string text) =>
        Glucose().Matches(text).Any(m => decimal.TryParse(m.Groups["n"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) && (n < GlucoseLow || n > GlucoseHigh));

    private static bool BloodPressureCrisis(string text) =>
        BloodPressure().Matches(text).Any(m =>
            int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture) > SystolicCrisis || int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) > DiastolicCrisis);

    private static Regex Word(string pattern) => new($"\\b(?:{pattern})\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "glucose 2.4", "sugar is 27", "2.8 mmol": a number within a few words of a glucose word.
    [GeneratedRegex("(?:glucose|sugar|mmol)\\b.{0,16}?(?<n>\\d{1,2}(?:\\.\\d)?)|(?<n>\\d{1,2}(?:\\.\\d)?)\\s*(?:mmol|glucose|sugar)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Glucose();

    [GeneratedRegex("\\b(?<s>\\d{2,3})\\s*(?:/|over)\\s*(?<d>\\d{2,3})\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BloodPressure();
}
