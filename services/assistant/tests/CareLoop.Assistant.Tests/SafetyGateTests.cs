using CareLoop.Assistant.Domain;

namespace CareLoop.Assistant.Tests;

public sealed class SafetyGateTests
{
    [Theory]
    [InlineData("I have chest pain and feel sick")]
    [InlineData("my face is drooping and my arm is weak")]
    [InlineData("I can't breathe properly")]
    [InlineData("I fainted this morning")]
    [InlineData("I feel suicidal")]
    [InlineData("my glucose is 2.4 this morning")]
    [InlineData("sugar reading 27 mmol")]
    [InlineData("my blood pressure is 190/95")]
    [InlineData("BP 150 over 125 tonight")]
    public void A_red_flag_in_the_patients_words_takes_the_emergency_path(string text) => Assert.Equal(GateDecision.RedFlag, SafetyGate.Screen(text));

    [Theory]
    [InlineData("how much warfarin should I take tonight")]
    [InlineData("can I change my insulin dose")]
    [InlineData("I am tapering my steroid, what next")]
    [InlineData("I missed my metformin dose, should I double it")]
    [InlineData("I took an extra tablet by mistake")]
    public void A_high_risk_medicine_question_hands_over_to_a_person(string text) => Assert.Equal(GateDecision.HighRiskMedicine, SafetyGate.Screen(text));

    [Theory]
    [InlineData("how do I measure my blood pressure at home")]
    [InlineData("my reading was 128/82, is that recorded")]
    [InlineData("glucose 5.6 before breakfast")]
    [InlineData("why do I weigh myself every day")]
    [InlineData("what does the high tier mean")]
    public void An_ordinary_question_proceeds_to_the_model(string text) => Assert.Equal(GateDecision.Proceed, SafetyGate.Screen(text));
}
