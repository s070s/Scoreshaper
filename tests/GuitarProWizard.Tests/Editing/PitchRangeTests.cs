using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

public sealed class PitchRangeTests : IDisposable
{
    // A guitar (standard tuning, lowest string E2 = 40), a bass (E1 = 28), a piano (program 0) and drums.
    private const string Band = "\\title \"R\" . \\track \"Guitar\" \\instrument 25 :4 0.6 2.6 3.6 0.1 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | "
        + "\\track \"Piano\" \\instrument 0 :4 c4 d4 e4 f4 | "
        + "\\track \"Drums\" \\instrument percussion :4 36 42 38 46 |";

    private readonly TempFolder folder = new("pitchrange");

    public PitchRangeTests() => TrackRanges.Store = new TrackRangeStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static Score Song() => TestSongs.FromAlphaTex(Band);

    // The Recycle Bin is faked: an old file is deleted.
    private static SongSaver Saver() => new(path => { File.Delete(path); return ""; }, _ => true, null, false);

    private static EditorScreen Open(Score score, string path = "") => new(new EditorSong(score, path, SongPlace.New, [], []));

    // The app reads a Guitar Pro file back as it was written; a MIDI file comes back as the same tracks (a new read of the song stands in for it).
    private static Score Reread(string path) => path.EndsWith(".mid", StringComparison.Ordinal) ? Song() : ScoreReader.LoadFile(path);

    [Fact]
    public void Default_ComesFromTheInstrumentFamily_AStringedTrackReachesItsLowestOpenString_ADrumTrackHasNone()
    {
        var score = Song();

        Assert.Equal(new PitchRange(40, 88), TrackRanges.Of(score.Tracks[0]));
        Assert.Equal(new PitchRange(28, 67), TrackRanges.Of(score.Tracks[1]));
        Assert.Equal(new PitchRange(21, 108), TrackRanges.Of(score.Tracks[2]));
        Assert.Null(TrackRanges.Of(score.Tracks[3]));

        Assert.True(new SetTuningCommand(0, [36, 43, 48, 53, 57, 62], 0, TuningKeep.Frets).Apply(score).Success);
        Assert.Equal(new PitchRange(36, 88), TrackRanges.Of(score.Tracks[0]));
    }

    [Theory]
    [InlineData("David", 40)]
    [InlineData("Lead Vocals", 36)]
    public void Default_DoesNotChangeWithTheSongsWords_AndASingersNameStillGivesTheVoiceRange(string name, int low)
    {
        var screen = Open(TestSongs.FromAlphaTex("\\title \"R\" . \\track \"" + name + "\" \\instrument 25 :4 22.1 20.1 19.1 17.1 |"));
        var expected = new PitchRange(low, 88);
        Assert.Equal(expected, TrackRanges.DefaultOf(screen.Score.Tracks[0]));

        Assert.True(screen.Apply(new SetLyricsCommand(0, 0, 0, "la la la la")).Success);
        Assert.Equal(expected, TrackRanges.DefaultOf(TestSongs.RoundTrip(screen.Score).Tracks[0]));

        Assert.True(screen.Undo().Success);
        Assert.Equal(expected, TrackRanges.DefaultOf(TestSongs.RoundTrip(screen.Score).Tracks[0]));
    }

    [Fact]
    public void Default_DoesNotChangeWithTheSongsWords_OnATrackWithoutStringsWithAVoiceSoundAndAnInstrumentName()
    {
        // Sound 53 is a voice and the name an instrument: only there do the words still say which family it is elsewhere.
        var screen = Open(TestSongs.FromAlphaTex("\\title \"R\" . \\track \"Piano\" \\instrument 53 :4 c4 d4 e4 f4 |"));
        var expected = TrackRanges.DefaultOf(screen.Score.Tracks[0]);

        Assert.True(screen.Apply(new SetLyricsCommand(0, 0, 0, "la la la la")).Success);

        Assert.Equal(expected, TrackRanges.DefaultOf(TestSongs.RoundTrip(screen.Score).Tracks[0]));
    }

    [Fact]
    public void Set_StoresTheRangeAndUndoGivesTheDefaultBack_RedoSetsItAgain()
    {
        var screen = Open(Song());
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new SetPitchRangeCommand(0, new PitchRange(45, 76)));

        Assert.True(result.Success, result.Message);
        Assert.Equal(new PitchRange(45, 76), TrackRanges.Of(screen.Score.Tracks[0]));
        Assert.Equal("E2 to E6", TrackRanges.DefaultOf(screen.Score.Tracks[0])!.Words);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Null(TrackRanges.Custom(screen.Score.Tracks[0]));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(new PitchRange(45, 76), TrackRanges.Custom(screen.Score.Tracks[0]));
    }

    [Fact]
    public void Set_RefusesALowAboveTheHigh_ADrumTrack_AndARangeThatIsAlreadySet()
    {
        var score = Song();

        Assert.False(new SetPitchRangeCommand(0, new PitchRange(80, 40)).Apply(score).Success);
        Assert.False(new SetPitchRangeCommand(0, new PitchRange(-1, 40)).Apply(score).Success);
        Assert.Equal("A drum track has no pitch range.", new SetPitchRangeCommand(3, new PitchRange(30, 60)).Apply(score).Message);
        Assert.Equal("The track already has its default range.", new SetPitchRangeCommand(0, null).Apply(score).Message);
        Assert.True(new SetPitchRangeCommand(0, new PitchRange(30, 60)).Apply(score).Success);
        Assert.Equal("The range is already F#1 to C4.", new SetPitchRangeCommand(0, new PitchRange(30, 60)).Apply(score).Message);
    }

    [Theory]
    [InlineData("song.gp")]
    [InlineData("song.mid")]
    public void SavedRange_SurvivesSaveAndReopenOfTheFile_AndTheDefaultLeavesNoEntry(string fileName)
    {
        var screen = Open(Song());
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(45, 76))).Success);
        string path = Path.Combine(folder.Path, fileName);

        Assert.Equal("", Saver().Save(screen.Score, path));
        var reopened = Open(Reread(path), path);

        Assert.Equal(new PitchRange(45, 76), TrackRanges.Custom(reopened.Score.Tracks[0]));
        Assert.Null(TrackRanges.Custom(reopened.Score.Tracks[1]));

        Assert.True(screen.Undo().Success);
        Assert.Equal("", Saver().Save(screen.Score, path));
        Assert.Null(TrackRanges.Custom(Open(Reread(path), path).Score.Tracks[0]));
    }

    [Fact]
    public void Tool_IsInTheInstrumentMenusWithCtrlF8_OkSetsTheRangeCancelChangesNothing_AndOneUndoStepTakesItBack()
    {
        var screen = Open(Song());
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("low", "A2").With("high", "E5"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Pitch range…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Strings and tuning").Children!.Single(item => item.Label == "Pitch range…");

        Assert.Equal("Ctrl+F8", barLine.KeyText);
        Assert.Equal(EditorAction.PitchRange, EditorKeys.Find("F8", true, false)!.Action);
        Assert.Equal("Ctrl+F8", line.Shortcut);
        Assert.True(EditorMenuBar.IsEnabled(barLine, new EditorMenuState(true, true, true, true, true, true, true, true, true)));

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(EditorTools.Registry.ForAction(EditorAction.PitchRange)!, screen).Success);
        Assert.Null(TrackRanges.Custom(screen.Score.Tracks[0]));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(new PitchRange(45, 76), TrackRanges.Custom(screen.Score.Tracks[0]));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Null(TrackRanges.Custom(screen.Score.Tracks[0]));
    }

    [Fact]
    public void Tool_PreviewCountsTheNotesOutside_TheDefaultActionClearsTheRange_AndALowAboveTheHighIsRefused()
    {
        var screen = Open(Song());
        var tool = EditorTools.Registry.ForAction(EditorAction.PitchRange)!;
        var values = ToolValues.Defaults(tool.Fields).With("low", "A2").With("high", "C3");

        Assert.Equal("Now: E2 to E6. Guitar: A2 to C3. 4 notes are outside it (drawn red).", tool.Preview!(screen, values));
        Assert.True(tool.Run(screen, values).Success);
        Assert.Equal(new PitchRange(45, 48), TrackRanges.Custom(screen.Score.Tracks[0]));

        Assert.True(tool.Run(screen, values.With("rangeAction", "Use the instrument's default")).Success);
        Assert.Null(TrackRanges.Custom(screen.Score.Tracks[0]));

        var refused = tool.Run(screen, values.With("low", "E5").With("high", "E2"));
        Assert.False(refused.Success);
        Assert.StartsWith("The lowest note must not be above the highest", refused.Message);
    }

    [Fact]
    public void Tool_OpensWithTheCursorTracksRange_NotTheLastOneTyped_AndThePreviewSaysWhatItHasNow()
    {
        var screen = Open(Song());
        screen.ActiveTrack = 1;
        var tool = EditorTools.Registry.ForAction(EditorAction.PitchRange)!;
        var store = new ToolSettingsStore(folder.Path);
        store.Save(tool, ToolValues.Defaults(tool.Fields).With("low", "A2").With("high", "C3"));
        ToolValues? opened = null;
        var runner = new ToolRunner(store, request =>
        {
            opened = request.Values;
            return null;
        });

        runner.Run(tool, screen);

        Assert.Equal("E1", opened!.Text("low"));
        Assert.Equal("G4", opened.Text("high"));
        Assert.StartsWith("Now: E1 to G4. Bass:", tool.Preview!(screen, opened));

        screen.ActiveTrack = 3;
        Assert.Empty(PitchRangeTool.StartWith(screen));
    }

    [Theory]
    [InlineData("Bass", 33, "C3 G2 D2 A1 E1 B0")]
    [InlineData("Mandolin", 25, "E5 A4 D4 G3")]
    public void AStringedTrackReaches24FretsAboveItsHighestString(string name, int program, string tuning)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"R\" . \\track \"{name}\" \\instrument {program} \\tuning {tuning} :4 24.1 r r r |");

        Assert.Empty(TrackRanges.OutsideNotes(score));
    }

    [Theory]
    [InlineData("Vocals", 52, "a2")]
    [InlineData("Contrabass", 43, "e1")]
    [InlineData("Tuba", 58, "f1")]
    public void ALowNoteTheInstrumentCanPlayIsNotOutsideItsRange(string name, int program, string note)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"R\" . \\track \"{name}\" \\instrument {program} :4 {note} r r r |");

        Assert.Empty(TrackRanges.OutsideNotes(score));
        Assert.True(new SetInstrumentCommand(0, program).Apply(score).Success);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(33)]
    [InlineData(0)]
    [InlineData(53)]
    [InlineData(40)]
    [InlineData(73)]
    public void TheRedNotesAndTheSoundChangeUseOneRange(int program)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"R\" . \\track \"T\" \\instrument {program} :4 c0 r r r |");
        var range = TrackRanges.DefaultOf(score.Tracks[0])!;

        var result = new SetInstrumentCommand(0, program).Apply(score);

        Assert.False(result.Success);
        Assert.Contains($"({range.Words})", result.Message);
    }

    [Fact]
    public void ASynthTrackHasNoLimit()
    {
        var score = TestSongs.FromAlphaTex("\\title \"R\" . \\track \"T\" \\instrument 81 :4 c4 r r r |");

        Assert.Equal(new PitchRange(0, 127), TrackRanges.DefaultOf(score.Tracks[0]));
    }
}
