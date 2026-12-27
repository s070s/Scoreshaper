using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Messages that name a key name the person's own key, not the standard one (SS-QB-C13-C05).</summary>
[Collection(LiveKeysCollection.Name)]
public class KeySentencesTests
{
    private const string Guitar = "\\title \"T\" . \\track \"G\" :4 0.6 r r r |";
    private const string NoStrings = "\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano :4 C4 r r r |";

    private static readonly Dictionary<string, string> OwnKeys = new()
    {
        ["CheckBarLengths"] = "Ctrl+Alt+L",
        ["SwitchPianoRoll"] = "Ctrl+Alt+F1",
        ["SwitchStaff"] = "Ctrl+Alt+F2",
        ["Rest"] = "Ctrl+Alt+F3",
        ["TapTempo"] = "Shift+F11",
        ["RollPoint"] = "Shift+F12",
    };

    [Fact]
    public void TheSentencesOfTheApp_NameTheOwnKeys() => WithOwnKeys(() =>
    {
        Assert.Equal("The bar length marks are off. Press Ctrl+Alt+L to show them again.", KeySentences.BarLengthMarksOff);
        Assert.Equal(" It applies when the piano roll is shown (Ctrl+Alt+F1).", KeySentences.AppliesInRoll);
        Assert.EndsWith("Ctrl+Alt+F3 enters a rest.", KeySentences.MidiEntryOn);
        Assert.Equal("Tap tempo: keep tapping Shift+F11 or the Tap button to the beat.", KeySentences.TapTempoHint);
    });

    [Fact]
    public void TheSentencesOfTheCore_NameTheOwnKeys() => WithOwnKeys(() =>
    {
        Assert.Equal("Show the piano roll first (Ctrl+Alt+F1).", RollShown.Refusal(null, true));
        Assert.EndsWith("next to the Point tool (Shift+F12).", RollCurveLimit.Guitar.Sentence);
        Assert.Equal("Press Ctrl+Alt+F2 to type on the staff, or type a fret.", Press(Guitar, "Enter"));
        Assert.Equal("This track has no strings: type a letter A to G, or press Ctrl+Alt+F2 to type on the staff.", Press(NoStrings, "5"));
    });

    [Fact]
    public void TheAppAsksForThoseSentences()
    {
        Assert.Contains("ShowNotice(KeySentences.BarLengthMarksOff)", AppSource.File("ViewModels", "EditorViewModel.SongCheck.cs"));
        Assert.Contains("KeySentences.MidiEntryOn", AppSource.File("ViewModels", "EditorViewModel.MidiKeyboard.cs"));
        Assert.Contains("ShowNotice(KeySentences.TapTempoHint)", AppSource.File("ViewModels", "PianoRollViewModel.Play.cs"));
        Assert.Contains("KeySentences.AppliesInRoll", AppSource.File("ViewModels", "PianoRollViewModel.Colours.cs"));
        Assert.DoesNotContain("(F3)", AppSource.File("ViewModels", "PianoRollViewModel.Guitar.cs"));
    }

    private static void WithOwnKeys(Action check)
    {
        EditorKeys.UseOverrides(OwnKeys);
        try
        {
            check();
        }
        finally
        {
            EditorKeys.UseOverrides(new Dictionary<string, string>());
        }
    }

    private static string Press(string alphaTex, string keyName)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        return keys.Do(EditorKeys.Find(keyName, false, false)!, keyName).Message;
    }
}
