using CareLoop.CareRecord.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace CareLoop.CareRecord.Tests.Domain;

public sealed class MrnAndDoseParsingTests
{
    private const string Alphanumeric = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private static readonly Gen<string> ValidMrnText =
        from first in Gen.Elements(Alphanumeric.ToCharArray())
        from middleLength in Gen.Choose(1, 30)
        from middle in Gen.ArrayOf(Gen.Elements((Alphanumeric + "-").ToCharArray()), middleLength)
        from last in Gen.Elements(Alphanumeric.ToCharArray())
        select $"{first}{new string(middle)}{last}";

    [Property]
    public Property An_mrn_parses_case_and_whitespace_insensitively_to_its_upper_case_form() =>
        Prop.ForAll(ValidMrnText.ToArbitrary(), text =>
            Mrn.TryParse($"  {text.ToLowerInvariant()} ", out var mrn) && mrn.Value == text);

    [Property]
    public Property Parsing_an_mrn_twice_gives_the_same_mrn() =>
        Prop.ForAll(ValidMrnText.ToArbitrary(), text =>
            Mrn.TryParse(text, out var once) && Mrn.TryParse(once.Value, out var twice) && once == twice);

    [Property]
    public Property An_mrn_containing_any_character_outside_letters_digits_and_hyphens_is_rejected() =>
        Prop.ForAll(
            ValidMrnText.ToArbitrary(),
            Gen.Elements(" /._@#'\"<>;".ToCharArray()).ToArbitrary(),
            (text, bad) => !Mrn.TryParse(text.Insert(1, bad.ToString()), out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AB")]
    [InlineData("-ABC")]
    [InlineData("ABC-")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456")]
    public void Rejects_an_mrn_that_is_missing_too_short_too_long_or_edged_by_a_hyphen(string? text) =>
        Assert.False(Mrn.TryParse(text, out _));

    private static readonly Gen<Dose> ValidDose =
        from thousandths in Gen.Choose(1, 10_000_000)
        from unit in Gen.Elements(Enum.GetValues<DoseUnit>())
        select new Dose(thousandths / 1000m, unit);

    [Property]
    public Property A_dose_written_out_parses_back_to_the_same_dose() =>
        Prop.ForAll(ValidDose.ToArbitrary(), dose => Dose.TryParse(dose.ToString(), out var parsed) && parsed == dose);

    [Theory]
    [InlineData("5 mg", 5, DoseUnit.Mg)]
    [InlineData("2.5mg", 2.5, DoseUnit.Mg)]
    [InlineData("10 units", 10, DoseUnit.Units)]
    [InlineData("1 Tablet", 1, DoseUnit.Tablet)]
    [InlineData("250 MCG", 250, DoseUnit.Mcg)]
    public void Parses_a_dose_with_or_without_a_space_and_in_any_case(string text, decimal amount, DoseUnit unit)
    {
        Assert.True(Dose.TryParse(text, out var dose));
        Assert.Equal(new Dose(amount, unit), dose);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("mg")]
    [InlineData("0 mg")]
    [InlineData("-5 mg")]
    [InlineData("5 spoonfuls")]
    [InlineData("1.2345 mg")]
    [InlineData("10001 mg")]
    [InlineData("five mg")]
    public void Rejects_a_dose_that_is_not_a_positive_amount_of_a_known_unit(string? text) =>
        Assert.False(Dose.TryParse(text, out _));
}
