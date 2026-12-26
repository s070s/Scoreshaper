using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollLetterKeyTests
{
    [Theory]
    [InlineData(false, true, true, "R", RollLetterKey.MidiRest)]
    [InlineData(true, true, true, "R", RollLetterKey.MidiRest)]
    [InlineData(false, true, true, "Z", RollLetterKey.NotUsed)]
    [InlineData(true, true, true, "Z", RollLetterKey.Piano)]
    [InlineData(true, true, false, "R", RollLetterKey.Piano)]
    [InlineData(true, false, true, "R", RollLetterKey.Piano)]
    [InlineData(false, true, false, "R", RollLetterKey.NotUsed)]
    [InlineData(false, false, true, "R", RollLetterKey.NotUsed)]
    public void ALetterKeyIsARestAPianoKeyOrTheRollsOwn(bool isPiano, bool entersNotes, bool hasMidiKeyboard, string key, RollLetterKey expected)
    {
        Assert.Equal(expected, RollLetterKeys.Of(new RollLetterKeySwitches(isPiano, entersNotes, hasMidiKeyboard), key));
    }

    [Fact]
    public void NeitherSwitchOfTheKeyboardChangesTheOther()
    {
        string source = AppSource.File("ViewModels", "PianoRollViewModel.Input.cs");

        Assert.DoesNotContain("EntersKeyboardNotes = false", source, StringComparison.Ordinal);
        Assert.DoesNotContain("isKeyboardPiano |=", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TheViewAsksForTheRestAlsoWithKeyboardPianoOff()
    {
        string source = AppSource.File("PianoRollView.xaml.cs");

        Assert.DoesNotContain("!model.IsKeyboardPiano", source, StringComparison.Ordinal);
    }
}
