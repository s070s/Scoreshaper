using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class WheelNotchesTests
{
    [Theory]
    [InlineData(new[] { 30, 30, 30, 30 }, 1)]
    [InlineData(new[] { 120 }, 1)]
    [InlineData(new[] { 60, -60 }, 0)]
    [InlineData(new[] { -120, -120 }, -2)]
    public void SmallSteps_CountOnceTheyMakeANotch(int[] deltas, int expected)
    {
        var wheel = new WheelNotches();

        Assert.Equal(expected, deltas.Sum(delta => wheel.Add(delta)));
    }

    [Fact]
    public void WhatIsLeftOver_IsForgottenWhenTheHeldKeysChange_OrOnReset()
    {
        var wheel = new WheelNotches();
        wheel.Add(90, "plain");

        Assert.Equal(0, wheel.Add(90, "shift"));
        wheel.Reset();
        Assert.Equal(0, wheel.Add(90, "shift"));
    }

    [Theory]
    [InlineData("PianoRollViewModel.Placing.cs", "stampWheel.Add(delta, (shift, ctrl))")]
    [InlineData("PianoRollViewModel.Mouse.cs", "stampWheel.Reset()")]
    public void TheStampWheelOfTheRoll_AddsTheStepsUp(string file, string call) =>
        Assert.Contains(call, AppSource.File("ViewModels", file));

    [Fact]
    public void EveryLineBetweenTwoParts_CannotTakeTheKeyboard_OrSavesAfterAKeyToo()
    {
        string view = AppSource.File("EditorView.xaml");

        var splitters = view.Split("<GridSplitter").Skip(1).Select(rest => rest[..rest.IndexOf("/>", StringComparison.Ordinal)]).ToList();

        Assert.NotEmpty(splitters);
        Assert.All(splitters, splitter => Assert.True(
            splitter.Contains("Focusable=\"False\"", StringComparison.Ordinal) || splitter.Contains("KeyUp=", StringComparison.Ordinal)));
    }
}
