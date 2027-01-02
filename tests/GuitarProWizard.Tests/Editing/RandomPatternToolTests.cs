using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class RandomPatternToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 {ch \"Am\"} 2.6 3.6 5.6 | 0.6 {ch \"F\"} 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    private static readonly int[] CClasses = [0, 4, 7];
    private static readonly int[] AmClasses = [9, 0, 4];
    private static readonly int[] FClasses = [5, 9, 0];
    private static readonly int[] CMajorClasses = [0, 2, 4, 5, 7, 9, 11];

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(RandomPatternTool.Fields).With("grid", "1/4").With("density", "100").With("longest", "1").With("root", "C").With("seed", "5"),
            (values, change) => values.With(change.Key, change.Value));

    private static EditorScreen Open(int firstBar = 1, int lastBar = 2)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, firstBar, lastBar);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen, int track, int bar) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Count > 0 ? (int)beat.Notes[0].RealValue : -1)];

    [Fact]
    public void Replace_WritesRandomNotesOverTheSelectedBarsOnly_InRangeAndScale_AndTheRestStays()
    {
        var screen = Open();
        var firstBar = Pitches(screen, 0, 0);
        var lastBar = Pitches(screen, 0, 3);

        var result = RandomPatternTool.Run(screen, Values(("lowest", "C3"), ("highest", "C4")));

        Assert.True(result.Success, result.Message);
        Assert.Equal(firstBar, Pitches(screen, 0, 0));
        Assert.Equal(lastBar, Pitches(screen, 0, 3));
        Assert.Equal([53, 59, 55, 60], Pitches(screen, 0, 1));
        Assert.Equal([59, 52, 52, 59], Pitches(screen, 0, 2));
    }

    [Fact]
    public void Replace_IsOneUndoStep_ThatRestoresTheSavedFileExactly()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(RandomPatternTool.Run(screen, Values()).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void NewTrack_HasTheSameBars_NotesOnlyInTheSelectedOnes_AndUndoRemovesIt()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = RandomPatternTool.Run(screen, Values(("target", "New track")));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal(4, screen.Score.Tracks[1].Staves[0].Bars.Count);
        Assert.Equal([-1], Pitches(screen, 1, 0));
        Assert.Equal([-1], Pitches(screen, 1, 3));
        Assert.Equal(4, Pitches(screen, 1, 1).Count(pitch => pitch >= 0));
        Assert.Equal(4, Pitches(screen, 1, 2).Count(pitch => pitch >= 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ChordTones_FollowTheTypedChordsOfEachBar_AndAnyNoteStaysInTheRange()
    {
        var screen = Open();

        Assert.True(RandomPatternTool.Run(screen, Values(("source", "Chord tones only"), ("chords", "Am F"), ("lowest", "C3"), ("highest", "C5"))).Success);

        Assert.All(Pitches(screen, 0, 1), pitch => Assert.Contains(pitch % 12, AmClasses));
        Assert.All(Pitches(screen, 0, 2), pitch => Assert.Contains(pitch % 12, FClasses));

        var any = Open();
        Assert.True(RandomPatternTool.Run(any, Values(("source", "Any note"), ("lowest", "C3"), ("highest", "C4"), ("density", "100"))).Success);
        Assert.All(Pitches(any, 0, 1).Concat(Pitches(any, 0, 2)), pitch => Assert.InRange(pitch, 48, 60));
    }

    [Fact]
    public void ChordTones_ReadTheChordNamesOfTheSongWhenNoneAreTyped()
    {
        var screen = Open(0, 1);

        Assert.True(RandomPatternTool.Run(screen, Values(("source", "Chord tones only"), ("lowest", "C3"), ("highest", "C5"))).Success);

        Assert.All(Pitches(screen, 0, 0), pitch => Assert.Contains(pitch % 12, AmClasses));
        Assert.All(Pitches(screen, 0, 1), pitch => Assert.Contains(pitch % 12, FClasses));
    }

    [Fact]
    public void Scale_KeepsEveryNoteInTheChosenScale_AndTheSameSeedGivesTheSameNotes()
    {
        var first = Open();
        var second = Open();

        Assert.True(RandomPatternTool.Run(first, Values(("density", "70"), ("longest", "2"), ("grid", "1/8"))).Success);
        Assert.True(RandomPatternTool.Run(second, Values(("density", "70"), ("longest", "2"), ("grid", "1/8"))).Success);

        Assert.Equal(Pitches(first, 0, 1), Pitches(second, 0, 1));
        Assert.All(Pitches(first, 0, 1).Concat(Pitches(first, 0, 2)).Where(pitch => pitch >= 0), pitch => Assert.Contains(pitch % 12, CMajorClasses));
    }

    [Fact]
    public void Refused_ForNoNotes_ARangeTheWrongWayRound_OrAChordNameThatIsNoChord()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal("The density gives no notes: raise it.", RandomPatternTool.Run(screen, Values(("density", "0"))).Message);
        Assert.Equal("The lowest pitch must not be above the highest pitch.", RandomPatternTool.Run(screen, Values(("lowest", "E4"), ("highest", "E2"))).Message);
        Assert.Equal("Xyz is not a chord: type names such as Am7, F#m or C/E (or Roman numerals such as vi or V7), or - for no chord.", RandomPatternTool.Fields.Single(field => field.Key == "chords").Problem("Am Xyz"));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal("8 random notes over 2 bars go into the selected bars.", RandomPatternTool.Preview(screen, Values()));
    }

    private const string PlainBar = "3.5 2.4 0.3 1.2";
    private const string NamedBar = "3.5{ch \"C\"} 2.4 0.3 1.2";

    /// <summary>Four bars of 4/4 with the chord name C above one of them, all selected.</summary>
    private static EditorScreen OpenWithCIn(int namedBar)
    {
        var bars = Enumerable.Range(0, 4).Select(bar => bar == namedBar ? NamedBar : PlainBar);
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" :4 {string.Join(" | ", bars)}"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 3);
        return screen;
    }

    private static ToolValues ChordToneValues(string chords = "") =>
        Values(("source", "Chord tones only"), ("chords", chords), ("lowest", "C3"), ("highest", "C5"));

    [Fact]
    public void ChordTones_ABarWithoutAName_KeepsTheChordBefore()
    {
        var screen = OpenWithCIn(0);

        var result = RandomPatternTool.Run(screen, ChordToneValues());

        Assert.True(result.Success, result.Message);
        Assert.All(Enumerable.Range(0, 4).SelectMany(bar => Pitches(screen, 0, bar)), pitch => Assert.Contains(pitch % 12, CClasses));
    }

    [Fact]
    public void ChordTones_BarsBeforeTheFirstName_AreNamed()
    {
        var screen = OpenWithCIn(2);
        const string Sentence = "Bars 1 and 2 have no chord yet: notes of the scale are used there.";

        Assert.Contains(Sentence, RandomPatternTool.Preview(screen, ChordToneValues()));
        Assert.Contains(Sentence, RandomPatternTool.Run(screen, ChordToneValues()).Message);

        Assert.All(Pitches(screen, 0, 3), pitch => Assert.Contains(pitch % 12, CClasses));
    }

    [Fact]
    public void ChordTones_ATypedDash_UsesTheScaleInItsBars()
    {
        var screen = OpenWithCIn(0);

        Assert.Contains("Bars 2 and 4 have no chord yet", RandomPatternTool.Preview(screen, ChordToneValues("C -").With(FollowMaps.Key, "")));
        Assert.True(RandomPatternTool.Run(screen, ChordToneValues("C -").With(FollowMaps.Key, "")).Success);

        Assert.All(Pitches(screen, 0, 2), pitch => Assert.Contains(pitch % 12, CClasses));
        Assert.Contains(Pitches(screen, 0, 1).Concat(Pitches(screen, 0, 3)), pitch => !CClasses.Contains(pitch % 12));
    }

    [Theory]
    [InlineData("Scale notes", true)]
    [InlineData("Chord tones only", true)]
    [InlineData("Any note", false)]
    public void TheScaleRows_AreShownWhereTheyDecideNotes(string source, bool isShown)
    {
        var values = Values(("source", source), ("scale", "Custom"));
        var rows = RandomPatternTool.Fields.Where(field => field.Key is "scale" or "root" or "custom");

        Assert.All(rows, field => Assert.Equal(isShown, field.ShownWhen!(values)));
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RandomPattern)!;

    [Fact]
    public void Settings_SaveToTheLibraryWithoutTheSeed_AndLoadAgainByName()
    {
        using var folder = new TempFolder("randomtool");
        var old = PatternLibraryTool.Store;
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            var screen = Open();
            var save = Values(("density", "40"), ("longest", "3")).With("libraryAction", "Save the settings to the library").With("libraryName", "Sparse");

            Assert.True(Tool().Run(screen, save).Success);
            var saved = PatternLibraryTool.Store.Find(PatternKinds.Random, "Sparse")!;
            Assert.Equal("40", saved.Settings["density"]);
            Assert.False(saved.Settings.ContainsKey("seed"));

            var fromLibrary = Open();
            var explicitly = Open();
            Assert.True(Tool().Run(fromLibrary, Values(("density", "100"), ("longest", "1")).With("libraryAction", "Load the library pattern").With("libraryName", "Sparse")).Success);
            Assert.True(Tool().Run(explicitly, Values(("density", "40"), ("longest", "3"))).Success);
            Assert.Equal(Pitches(explicitly, 0, 1), Pitches(fromLibrary, 0, 1));
            Assert.Equal(Pitches(explicitly, 0, 2), Pitches(fromLibrary, 0, 2));
            Assert.Equal("There is no saved pattern called Nope.", Tool().Run(Open(), Values().With("libraryAction", "Load the library pattern").With("libraryName", "Nope")).Message);
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlShiftF10_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("randomtoolmenu");
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var chosen = Values();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => chosen);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Random pattern…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == RandomPatternTool.Group).Children!.Single(item => item.Label == "Random pattern…");

        Assert.Equal("Ctrl+Shift+F10", barLine.KeyText);
        Assert.Equal(EditorAction.RandomPattern, EditorKeys.Find("F10", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F10", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(4, Pitches(screen, 0, 1).Count(pitch => pitch >= 0));
    }

    [Fact]
    public void NewTrack_IsTunedLikeTheSelectedTrack()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song.Replace("\\track \"A\"", "\\track \"A\" \\tuning E4 B3 G3 D3 A2 D2")), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 2);

        var result = RandomPatternTool.Run(screen, Values(("target", "New track")));

        Assert.True(result.Success, result.Message);
        int[] dropD = [38, 45, 50, 55, 59, 64];
        Assert.Equal(dropD, Tunings.LowToHigh(screen.Score.Tracks[0].Staves[0]));
        Assert.Equal(dropD, Tunings.LowToHigh(screen.Score.Tracks[1].Staves[0]));
    }

    private static EditorScreen OpenInAMinor()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 2.4 3.4 5.4 7.4 | 2.4 3.4 5.4 7.4 | 2.4 3.4 5.4 7.4 | 2.4 3.4 5.4 7.4 |"), "", SongPlace.New, [], []));
        foreach (var masterBar in screen.Score.MasterBars)
        {
            masterBar.KeySignatureType = AlphaTab.Model.KeySignatureType.Minor;
        }

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 3);
        return screen;
    }

    private static ToolValues ChordTones(string chords) => Values(("source", "Chord tones only"), ("chords", chords), ("lowest", "C3"), ("highest", "C5"));

    [Fact]
    public void ChordTones_InAMinorSong_CountTheNumeralsFromTheMinorKey()
    {
        var screen = OpenInAMinor();

        Assert.True(RandomPatternTool.Run(screen, ChordTones("i")).Success);

        Assert.All(Enumerable.Range(0, 4).SelectMany(bar => Pitches(screen, 0, bar)), pitch => Assert.Contains(pitch % 12, AmClasses));
    }

    [Fact]
    public void Preview_OfChordTones_NamesTheChords_AndExplainsANumeralWithB()
    {
        Assert.Equal("16 random notes over 4 bars on the chords Am F C G go into the selected bars.", RandomPatternTool.Preview(OpenInAMinor(), ChordTones("i VI III VII")));
        Assert.Equal("16 random notes over 4 bars on the chords Am E Am E go into the selected bars. bVI counts from the minor scale and is E here; for F choose VI.",
            RandomPatternTool.Preview(OpenInAMinor(), ChordTones("i bVI")));
    }

    [Fact]
    public void ChordTones_OfABarWithSeveralChordNames_FollowTheFirst_AndTheMessageSaysSo()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 0.6 {ch \"C\"} 2.6 3.6 {ch \"B\"} 5.6 | 0.6 {ch \"F\"} 2.6 3.6 {ch \"F\"} 5.6 |";
        EditorScreen Screen()
        {
            var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
            screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
            return screen;
        }

        var run = Screen();

        var result = RandomPatternTool.Run(run, Values(("source", "Chord tones only"), ("lowest", "C3"), ("highest", "C5"), (FollowMaps.Key, "")));

        Assert.Equal("Bar 1 has more than one chord: the first one is used for the whole bar.", result.Message);
        Assert.All(Pitches(run, 0, 0), pitch => Assert.Contains(pitch % 12, CClasses));
        Assert.Equal("", RandomPatternTool.Run(Screen(), ChordTones("C")).Message);
    }

    [Fact]
    public void WithNoFittingNoteFromBar5On_TheSentenceNamesBar5()
    {
        string song = "\\title \"T\" . :1 " + string.Join(" | ", Enumerable.Repeat("3.6", 8));
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 4, 7);

        var result = RandomPatternTool.Run(screen, Values(("source", "Chord tones only"), ("chords", "C C C C"), ("lowest", "D4"), ("highest", "D#4")));

        Assert.False(result.Success);
        Assert.StartsWith("No note between the lowest and the highest pitch fits bar 5", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NewTrack_HasTheCapoOfTheSelectedTrack_SoItSoundsLikeTheSelectedBars_AlsoAfterUndoAndRedo()
    {
        string song = Song.Replace("\\track \"A\"", "\\track \"A\" \\capo 5");
        var inTheBars = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        var inANewTrack = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        inTheBars.Selection.SelectBars(inTheBars.Score, 0, 0, 1, 2);
        inANewTrack.Selection.SelectBars(inANewTrack.Score, 0, 0, 1, 2);

        Assert.True(RandomPatternTool.Run(inTheBars, Values()).Success);
        Assert.True(RandomPatternTool.Run(inANewTrack, Values(("target", "New track"))).Success);
        Assert.True(inANewTrack.Undo().Success);
        Assert.True(inANewTrack.Redo().Success);

        Assert.Equal(5, (int)inANewTrack.Score.Tracks[1].Staves[0].Capo);
        Assert.Equal(Pitches(inTheBars, 0, 1), Pitches(inANewTrack, 1, 1));
        Assert.Equal(Pitches(inTheBars, 0, 2), Pitches(inANewTrack, 1, 2));
    }
}
