using CareLoop.CareCoordination.Domain;

namespace CareLoop.CareCoordination.Tests;

public sealed class PriorityRulesTests
{
    [Theory]
    [InlineData(CareTier.High, "BloodPressure", Priority.Urgent)]
    [InlineData(CareTier.High, "Weight", Priority.Urgent)]
    [InlineData(CareTier.High, "Glucose", Priority.High)]
    [InlineData(CareTier.Medium, "Weight", Priority.High)]
    [InlineData(CareTier.Medium, "Glucose", Priority.Medium)]
    [InlineData(CareTier.Low, "BloodPressure", Priority.Medium)]
    [InlineData(CareTier.Low, "Glucose", Priority.Low)]
    public void Maps_tier_and_alert_kind_to_a_priority(CareTier tier, string kind, Priority expected) =>
        Assert.Equal(expected, PriorityRules.For(tier, kind));

    [Theory]
    [InlineData(CareTier.High, Priority.High)]
    [InlineData(CareTier.Medium, Priority.Medium)]
    [InlineData(CareTier.Low, Priority.Low)]
    public void An_alert_kind_the_table_does_not_name_falls_back_to_the_tier_default(CareTier tier, Priority expected) =>
        Assert.Equal(expected, PriorityRules.For(tier, "SomethingNew"));

    [Fact]
    public void Every_tier_and_known_kind_has_a_rule_so_no_alert_is_ever_unranked() =>
        Assert.All(Enum.GetValues<CareTier>(), tier => Assert.All(PriorityRules.KnownKinds, kind => Assert.True(PriorityRules.Has(tier, kind))));
}
