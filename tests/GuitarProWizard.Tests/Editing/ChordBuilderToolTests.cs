using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ChordBuilderToolTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar, then C3 B2 A2 G2 (the notes of C major, so the song key is C).
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";
    private const string Bass = "\\title \"B\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 3.4 3.4 3.4 3.4 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.ChordBuilder)!;

    private static Beat BeatOf(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int[] PitchesOf(Beat beat) => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray();

    private static string LabelOf(Beat beat) => beat.Voice.Bar.Staff.Chords!.Get(beat.ChordId!)!.Name;

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    [Fact]
    public void Dialog_StartsOnTheSongKeyMajorGuitarShapeWithTheChordName_AndEveryDefaultIsGood()
    {
        Assert.All(ChordBuilderTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("Song key", defaults.Text("root"));
        Assert.Equal("Major", defaults.Text("quality"));
        Assert.Equal("Guitar shape", defaults.Text("voicing"));
        Assert.Equal("Chord name", defaults.Text("label"));
    }

    [Fact]
    public void Run_BuildsTheSongKeyChordOnEverySelectedBeat_WithItsNameAbove_InOneUndoStep()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("4 beats become C.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.All(Enumerable.Range(0, 4), beat =>
        {
            Assert.Equal([48, 52, 55, 60, 64], PitchesOf(BeatOf(screen, 0, beat)));
            Assert.Equal("C", LabelOf(BeatOf(screen, 0, beat)));
        });
        Assert.Single(BeatOf(screen, 1, 0).Notes);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Null(BeatOf(screen, 0, 0).ChordId);
    }

    [Fact]
    public void Run_CanWriteTheRomanNumeralInTheSongKey_OrNoLabel_AndAppliesTheSettings()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("root", "A").With("quality", "Minor 7").With("label", "Roman numeral").With("voicing", "Close").With("octave", "2");

        Assert.True(Tool().Run(screen, values).Success);
        Assert.Equal("vi7", LabelOf(BeatOf(screen, 0, 0)));
        Assert.Equal([45, 48, 52, 55], PitchesOf(BeatOf(screen, 0, 0)));

        var other = Open(InC);
        SelectBar(other, 0);
        Assert.True(Tool().Run(other, ToolValues.Defaults(Tool().Fields).With("label", "No label")).Success);
        Assert.Null(BeatOf(other, 0, 0).ChordId);
    }

    [Fact]
    public void Run_RomanNumeral_InASongWrittenInMinor_CountsFromTheMinorKeysFirstNote()
    {
        var screen = Open(InC);
        // The Key signature command gives every bar of a stretch the same type.
        screen.Score.MasterBars[0].KeySignatureType = KeySignatureType.Minor;
        screen.Score.MasterBars[1].KeySignatureType = KeySignatureType.Minor;
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("root", "A").With("quality", "Minor").With("label", "Roman numeral");

        Assert.True(Tool().Run(screen, values).Success);
        Assert.Equal("i", LabelOf(BeatOf(screen, 0, 0)));

        SelectBar(screen, 1);
        Assert.True(Tool().Run(screen, values.With("root", "C").With("quality", "Major")).Success);
        Assert.Equal("III", LabelOf(BeatOf(screen, 1, 0)));
    }

    [Fact]
    public void Preview_NamesTheChord_CountsBeatsThatCannotPlayIt_AndSaysWhatIsWrongWithTheSettings()
    {
        var bass = Open(Bass);
        SelectBar(bass, 0);
        Assert.Equal("0 beats become Cmaj13, 4 cannot be played there.", Tool().Preview!(bass, ToolValues.Defaults(Tool().Fields).With("root", "C").With("quality", "Major 13")));

        var screen = Open(InC);
        SelectBar(screen, 0);
        Assert.Equal("This chord has 3 notes, so the inversion can be 0 to 2.", Tool().Preview!(screen, ToolValues.Defaults(Tool().Fields).With("inversion", "3")));
        Assert.False(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("inversion", "3")).Success);
    }

    [Fact]
    public void ADropThreeThatCannotBePlayed_IsWrittenAsAGuitarShape_AndPreviewAndMessageSayIt()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("root", "C").With("quality", "Major").With("voicing", "Drop 3");
        const string note = "(as Guitar shape: Drop 3 cannot be played here)";

        Assert.Equal($"4 beats become C {note}.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);
        Assert.True(result.Success);
        Assert.Equal(note, result.Message);

        var asChosen = Open(InC);
        SelectBar(asChosen, 0);
        Assert.Equal("4 beats become C.", Tool().Preview!(asChosen, values.With("voicing", "Guitar shape")));
        Assert.Equal("", Tool().Run(asChosen, values.With("voicing", "Guitar shape")).Message);
    }

    [Fact]
    public void Tool_IsInTheHarmonyMenusWithCtrlShiftW_OkBuildsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("chordbuilder");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Chord builder…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Harmony").Children!.Single(item => item.Label == "Chord builder…");

        Assert.Equal("Ctrl+Shift+W", barLine.KeyText);
        Assert.Equal(EditorAction.ChordBuilder, EditorKeys.Find("W", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+W", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([43], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([48, 52, 55, 60, 64], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Run_OnABarTheTrackDoesNotPlay_LeavesTheBarFourQuartersLong_AndUndoGivesItBack()
    {
        var screen = Open(InC);
        NoteEntryTests.MakeUnused(screen.Score, 0, Duration.Quarter);
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectBar(screen, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields));

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(3840, beats.Sum(beat => beat.DisplayDuration));
        Assert.Equal(5, beats[0].Notes.Count);
        Assert.Equal(Duration.Quarter, beats[0].Duration);
        Assert.All(beats.Skip(1), beat => Assert.True(beat.IsEmpty));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Run_OnASelectedUnusedBarWithFourVoices_WritesTheChordInVoiceOneOnly()
    {
        var screen = Open(InC);
        SelectionTests.AddUnusedVoices(screen.Score);
        NoteEntryTests.MakeUnused(screen.Score, 0, Duration.Quarter);
        var before = EditTestHelper.SavedContent(screen.Score);
        SelectBar(screen, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields));

        Assert.True(result.Success, result.Message);
        var voices = screen.Score.Tracks[0].Staves[0].Bars[0].Voices;
        Assert.Equal(3840, voices[0].Beats.Sum(beat => beat.DisplayDuration));
        Assert.Equal(5, voices[0].Beats[0].Notes.Count);
        Assert.All(voices.Skip(1).SelectMany(voice => voice.Beats), beat => Assert.True(beat.IsEmpty && beat.Notes.Count == 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
