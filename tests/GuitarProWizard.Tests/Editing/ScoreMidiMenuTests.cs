using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-MIDIKEY-STEP, -RECORD and -DRUM: the lines in the Note and Play menus, the remembered switch, and the key hint of a drum button.</summary>
public class ScoreMidiMenuTests
{
    private static readonly EditorMenuState OpenSong = new(true, true, true, true, true, false, false, false, false);
    private static readonly EditorMenuState NoSong = new(false, false, false, false, false, false, false, false, false);

    private static MenuBarItem LineOf(string menu, string label) => EditorMenuBar.Menus.Single(candidate => candidate.Title == menu).Lines.Single(item => item.Label == label);

    [Fact]
    public void TheMidiKeyboardLine_IsInTheNoteMenu_AsATickedSwitchWithNoKey_AndStaysOnWithoutASong()
    {
        var line = LineOf("Note", EditorMenuBar.MidiKeyboardLine);

        Assert.Equal("MIDI keyboard", line.Label);
        Assert.Equal(MenuSetting.MidiKeyboard, line.Setting);
        Assert.Null(line.Action);
        Assert.Equal("", line.KeyText);
        Assert.False(EditorMenuBar.IsTickOnly(line.Setting));
        Assert.True(EditorMenuBar.IsEnabled(line, NoSong));
        Assert.True(EditorMenuBar.IsEnabled(line, OpenSong));
    }

    [Fact]
    public void TheRecordLine_IsInThePlayMenu_WithNoKey_AndNeedsASong()
    {
        var line = LineOf("Play", EditorMenuBar.RecordLine);

        Assert.Equal("Record", line.Label);
        Assert.Equal(MenuSetting.Record, line.Setting);
        Assert.Equal("", line.KeyText);
        Assert.False(EditorMenuBar.IsEnabled(line, NoSong));
        Assert.True(EditorMenuBar.IsEnabled(line, OpenSong));
        Assert.Equal(EditorMenuBar.NeedsSongReason, EditorMenuBar.OffReason(line, NoSong));
    }

    [Fact]
    public void NoKeyIsBoundToTheTwoLines_SoNoKeyOfTheGuitarProTableOrTheEditorListChanges()
    {
        // Guitar Pro 8 has no key for MIDI entry or recording; the lines are found in the menus and with Find a tool.
        Assert.DoesNotContain(EditorKeys.All, row => row.Action.ToString() is "Record" or "MidiKeyboard" or "MidiKeyboardEntry");
        var found = ToolSearch.FindItems(EditorTools.Registry, "midi keyboard", OpenSong, []);
        Assert.Contains(found, item => item.Line.Setting == MenuSetting.MidiKeyboard);
    }

    [Fact]
    public void TheSwitch_IsOffByDefault_AndAnOldSettingsFileLoadsItOff()
    {
        Assert.False(new EditorSettings().MidiKeyboardEntry);
        Assert.False(new WizardSettings().Editor.MidiKeyboardEntry);
    }

    [Theory]
    [InlineData(36, "36 C2")]
    [InlineData(38, "38 D2")]
    [InlineData(42, "42 F#2")]
    [InlineData(49, "49 C#3")]
    public void ADrumButton_ShowsItsGeneralMidiKey_AsNumberAndNoteName(int sound, string hint)
    {
        Assert.Equal(hint, PaneEntry.DrumKeyHint(sound));
    }

    [Fact]
    public void EveryPieceOfTheStandardKit_HasAKeyHint_AndTheTipAlreadyNamesTheNumber()
    {
        var staff = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 r r r r |").Tracks[0].Staves[0];

        var pieces = DrumKit.PiecesOf(staff);

        Assert.Equal(18, pieces.Count);
        Assert.All(pieces, piece => Assert.StartsWith($"{piece.Sound} ", PaneEntry.DrumKeyHint(piece.Sound)));
    }
}
