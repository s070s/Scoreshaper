using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class OstinatoToolTests
{
    // Bar 1 holds the motif E3 F3 G3 A3 (string 4, frets 2 3 5 7), every bar names its chord above the first beat.
    private const string Song = "\\title \"T\" . \\track \"A\" :4 2.4 {ch \"C\"} 3.4 5.4 7.4 | 2.4 {ch \"F\"} 3.4 5.4 7.4 | 2.4 {ch \"G\"} 3.4 5.4 7.4 | 2.4 {ch \"Am\"} 3.4 5.4 7.4 |";

    private static readonly int[] MajorRoots = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] PentatonicRoots = [0, 2, 4, 7, 9];
    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);

    /// <summary>No tick under Follow the maps: the chords of the tool count, one for each bar.</summary>
    private static readonly (string, string) NoMap = (FollowMaps.Key, "");

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(OstinatoTool.Fields).With("root", "C"), (values, change) => values.With(change.Key, change.Value));

    private static EditorScreen Open(int lastBar = 3)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, lastBar);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen, int track, int bar) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Count > 0 ? (int)beat.Notes[0].RealValue : -1)];

    [Fact]
    public void TheFirstBarsStringsStay_AlsoOneStepUp_AndAChordKeepsBothNotesOfOnePitch()
    {
        const string riff = "\\title \"T\" . \\track \"A\" :4 5.2 {ch \"C\"} (5.2 0.1) 8.2 r | r.1 {ch \"D\"} |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(riff), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = OstinatoTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Equal([[(2, 5)], [(1, 0), (2, 5)], [(2, 8)], []], PatternInsertTests.Places(screen.Score, 0, 0));
        Assert.Equal([[(2, 6)], [(1, 1), (2, 6)], [(2, 10)], []], PatternInsertTests.Places(screen.Score, 0, 1));
    }

    [Fact]
    public void StepsTo_CountsTheScaleStepsFromTheKeyNoteToTheChordRoot_UpToHalfTheScaleAndDownBeyond()
    {
        Assert.Equal([0, 1, 2, 3, -3, -2, -1], MajorRoots.Select(root => OstinatoPattern.StepsTo(root, CMajor)));
        Assert.Equal(0, OstinatoPattern.StepsTo(1, CMajor));
        Assert.Equal(1, OstinatoPattern.StepsTo(9, new ScaleChoice(ScaleTable.Find("Major")!, 7)));
        Assert.Equal([0, 1, 2, -2, -1], PentatonicRoots.Select(root => OstinatoPattern.StepsTo(root, new ScaleChoice(ScaleTable.Find("Major Pentatonic")!, 0))));
    }

    [Fact]
    public void Build_RepeatsAShortMotifInsideEachBar_CutsALongOneAtTheBarLine_AndMovesPerChord()
    {
        var motif = new PatternNotes(1920, false, 0, "Major", [new PatternStep(0, 960, [60]), new PatternStep(960, 960, [64])]);
        var chords = new[] { BarChords.Parse("C"), BarChords.Parse("D") };

        var pattern = OstinatoPattern.Build(motif, [3840, 1440], chords, CMajor);

        Assert.Equal([(0, 960, 60), (960, 960, 64), (1920, 960, 60), (2880, 960, 64), (3840, 960, 62), (4800, 480, 65)], pattern.Steps.Select(step => (step.Start, step.Length, step.Pitches[0])));
        Assert.Equal(5280, pattern.LengthTicks);
    }

    [Fact]
    public void ChordNamesOfTheSong_MoveTheMotifDiatonicallyToEachBarsChordRoot_NoteByNote()
    {
        var screen = Open();

        var result = OstinatoTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Equal([52, 53, 55, 57], Pitches(screen, 0, 0));
        Assert.Equal([57, 59, 60, 62], Pitches(screen, 0, 1));
        Assert.Equal([47, 48, 50, 52], Pitches(screen, 0, 2));
        Assert.Equal([48, 50, 52, 53], Pitches(screen, 0, 3));
        Assert.Equal("", result.Message);
    }

    [Fact]
    public void ATypedProgression_WinsOverTheSongsChordNames_AndAnUnknownWordKeepsTheChordBefore()
    {
        var screen = Open();

        var result = OstinatoTool.Run(screen, Values(NoMap, ("chords", "I IV V vi")));

        Assert.True(result.Success, result.Message);
        Assert.Equal([[52, 53, 55, 57], [57, 59, 60, 62], [47, 48, 50, 52], [48, 50, 52, 53]], Enumerable.Range(0, 4).Select(bar => Pitches(screen, 0, bar)));

        var bare = Open(1);
        var message = OstinatoTool.Run(bare, Values(NoMap, ("chords", "- F"))).Message;
        Assert.Equal("Bar 1 has no chord yet: the motif stays as written there.", message);
        Assert.Equal([52, 53, 55, 57], Pitches(bare, 0, 0));
        Assert.Equal([57, 59, 60, 62], Pitches(bare, 0, 1));
    }

    [Fact]
    public void Preview_SpellsTheChordsByTheSongsKey_BbInFMajorAndNotASharp()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" \\ks F :4 2.4 {ch \"F\"} 3.4 5.4 7.4 | 2.4 {ch \"Bb\"} 3.4 5.4 7.4 | 2.4 {ch \"Eb\"} 3.4 5.4 7.4 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 2);

        Assert.Equal("The motif repeats over 3 bars on the chords F Bb Eb and goes into the selected bars.", OstinatoTool.Preview(screen, Values(("root", "F"))));
    }

    [Fact]
    public void SeveralBarsWithoutAChord_AreNamedInOneSentence_AndARestFirstBarSaysSo()
    {
        var bare = Open(1);
        Assert.Equal("Bars 1 and 2 have no chord yet: the motif stays as written there.", OstinatoTool.Run(bare, Values(NoMap, ("chords", "- -"))).Message);

        var rests = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :1 r | :4 2.4 3.4 5.4 7.4 |"), "", SongPlace.New, [], []));
        rests.Selection.SelectBars(rests.Score, 0, 0, 0, 1);
        Assert.Equal("The first selected bar has only rests.", OstinatoTool.Run(rests, Values()).Message);
    }

    [Fact]
    public void Undo_RestoresTheSavedFileExactly_ForBarsAndForANewTrack()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(OstinatoTool.Run(screen, Values()).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        Assert.True(OstinatoTool.Run(screen, Values(("target", "New track"))).Success);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal([57, 59, 60, 62], Pitches(screen, 1, 1));
        Assert.Equal([52, 53, 55, 57], Pitches(screen, 0, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ALibraryMotif_IsMovedIntoTheKeyAndThenToEachChord_AndAMissingOneIsRefused()
    {
        using var folder = new TempFolder("ostinatotool");
        var old = PatternLibraryTool.Store;
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            var screen = Open(1);

            var result = OstinatoTool.Run(screen, Values(("motif", "Pattern from the library"), ("motifName", "Walking bass"), ("chords", "C F")));

            Assert.True(result.Success, result.Message);
            Assert.Equal([48, 50, 52, 55], Pitches(screen, 0, 0));
            Assert.Equal([53, 55, 57, 60], Pitches(screen, 0, 1));

            var missing = OstinatoTool.Run(Open(1), Values(("motif", "Pattern from the library"), ("motifName", "Nope")));
            Assert.Equal("There is no saved note pattern called Nope.", missing.Message);
            Assert.Equal("There is no saved note pattern called Nope.", OstinatoTool.Preview(Open(1), Values(("motif", "Pattern from the library"), ("motifName", "Nope"))));
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void Preview_NamesTheChordsOfEachBar()
    {
        Assert.Equal("The motif repeats over 4 bars on the chords C F G Am and goes into the selected bars.", OstinatoTool.Preview(Open(), Values()));
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlShiftF12_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("ostinatotoolmenu");
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForAction(EditorAction.Ostinato)!;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => Values());
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Ostinato…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == OstinatoTool.Group).Children!.Single(item => item.Label == "Ostinato…");

        Assert.Equal("Ctrl+Shift+F12", barLine.KeyText);
        Assert.Equal(EditorAction.Ostinato, EditorKeys.Find("F12", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F12", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(tool, screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal([57, 59, 60, 62], Pitches(screen, 0, 1));
    }

    // The same motif (E F G A) in every bar, without chord names, in a song that is written in A minor.
    private static EditorScreen OpenInAMinor(int lastBar = 3)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 2.4 3.4 5.4 7.4 | 2.4 3.4 5.4 7.4 | 2.4 3.4 5.4 7.4 | 2.4 3.4 5.4 7.4 |"), "", SongPlace.New, [], []));
        foreach (var masterBar in screen.Score.MasterBars)
        {
            masterBar.KeySignatureType = AlphaTab.Model.KeySignatureType.Minor;
        }

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, lastBar);
        return screen;
    }

    [Fact]
    public void InAMinorSong_NumeralsFollowTheMinorScale()
    {
        var values = Values(("root", "Song key"), ("chords", "i VI III VII"));

        Assert.Equal("The motif repeats over 4 bars on the chords Am F C G and goes into the selected bars.", OstinatoTool.Preview(OpenInAMinor(), values));
    }

    [Fact]
    public void ANumeralWithB_OnAStepThatIsAlreadyLow_IsExplainedUnderTheSettings()
    {
        var minor = OpenInAMinor(1);
        Assert.Equal("The motif repeats over 2 bars on the chords Am E and goes into the selected bars. bVI counts from the minor scale and is E here; for F choose VI.",
            OstinatoTool.Preview(minor, Values(("root", "Song key"), ("chords", "i bVI"))));
        Assert.DoesNotContain("counts from", OstinatoTool.Preview(minor, Values(("root", "Song key"), ("chords", "i VI"))), StringComparison.Ordinal);
        Assert.DoesNotContain("counts from", OstinatoTool.Preview(Open(), Values(("chords", "I bVII"))), StringComparison.Ordinal);
    }

    [Fact]
    public void Preview_OfManyBars_NamesEightChordsAndCountsTheRest()
    {
        const string fourBars = ":4 2.4 {ch \"C\"} 3.4 5.4 7.4 | 2.4 {ch \"F\"} 3.4 5.4 7.4 | 2.4 {ch \"G\"} 3.4 5.4 7.4 | 2.4 {ch \"Am\"} 3.4 5.4 7.4 |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" {fourBars} {fourBars} {fourBars}"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 9);

        Assert.Equal("The motif repeats over 10 bars on the chords C F G Am C F G Am and 2 more and goes into the selected bars.", OstinatoTool.Preview(screen, Values()));
    }

    [Fact]
    public void ABarWithSeveralChordNames_FollowsTheFirst_AndTheSentenceAndThePreviewSayIt()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 2.4 {ch \"C\"} 3.4 5.4 {ch \"G\"} 7.4 | 2.4 {ch \"F\"} 3.4 5.4 {ch \"F\"} 7.4 | "
            + "2.4 {ch \"G\"} 3.4 5.4 {ch \"N.C.\"} 7.4 | 2.4 {ch \"Am\"} 3.4 5.4 {ch \"E\"} 7.4 |";
        EditorScreen Screen()
        {
            var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
            screen.Selection.SelectBars(screen.Score, 0, 0, 0, 3);
            return screen;
        }

        const string sentence = "Bars 1 and 4 have more than one chord: the first one is used for the whole bar.";
        var run = Screen();
        Assert.Equal("The motif repeats over 4 bars on the chords C F G Am and goes into the selected bars. " + sentence, OstinatoTool.Preview(run, Values(NoMap)));

        var result = OstinatoTool.Run(run, Values(NoMap));

        Assert.Equal(sentence, result.Message);
        Assert.Equal([[52, 53, 55, 57], [57, 59, 60, 62], [47, 48, 50, 52], [48, 50, 52, 53]], Enumerable.Range(0, 4).Select(bar => Pitches(run, 0, bar)));
        Assert.Equal("", OstinatoTool.Run(Screen(), Values(NoMap, ("chords", "I IV V vi"))).Message);
    }

    [Fact]
    public void AMotifFromTheFirstBar_LeavesTheOtherVoice_AndSaysSo()
    {
        const string twoVoices = "\\title \"T\" . \\track \"A\" :4 5.2 6.2 8.2 r | 5.2 6.2 8.2 r | \\voice :4 0.6 0.6 0.6 0.6 | r.1 |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(twoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Contains("Voice 2 of these bars stays as it is.", OstinatoTool.Preview(screen, Values()), StringComparison.Ordinal);
        var result = OstinatoTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Contains("Voice 2 of these bars stays as it is.", result.Message, StringComparison.Ordinal);
        Assert.Equal(4, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.Sum(beat => beat.Notes.Count));
    }

    // ----- The whole first bar is the motif (SS-QB14-C05-C04) -----

    private const string RestThenRiff = "\\title \"T\" . \\track \"A\" :8 r 2.4 3.4 5.4 7.4 5.4 3.4 2.4 | :1 r |";

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void TheFirstBar_IsTheWholeMotif_AlsoWhenTheSelectionBeginsLaterInIt(int firstSelectedBeat)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(RestThenRiff), "", SongPlace.New, [], []));
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        screen.Selection.SelectBeat(bars[0].Voices[0].Beats[firstSelectedBeat]);
        screen.Selection.ExtendTo(bars[1].Voices[0].Beats[0]);

        var result = OstinatoTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        int[] riff = [-1, 52, 53, 55, 57, 55, 53, 52];
        Assert.Equal(riff, Pitches(screen, 0, 0));
        Assert.Equal(riff, Pitches(screen, 0, 1));
    }

    [Fact]
    public void OneSelectedNoteOfAChord_TakesTheWholeChordIntoTheMotif()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 (2.4 2.3) r r r | :1 r |"), "", SongPlace.New, [], []));
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        screen.Selection.SelectNote(bars[0].Voices[0].Beats[0].Notes[0]);
        screen.Selection.Toggle(bars[1].Voices[0].Beats[0]);

        var result = OstinatoTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        // The rests of the motif are written as one.
        Assert.Equal([2, 0], screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.Select(beat => beat.Notes.Count));
    }

    [Fact]
    public void ALibraryMotifWithoutAName_AsksForTheSavedPattern()
    {
        var screen = Open();
        var values = Values(("motif", "Pattern from the library"), ("motifName", ""));

        Assert.Equal("Choose the saved pattern first.", OstinatoTool.Preview(screen, values));
        Assert.Equal("Choose the saved pattern first.", OstinatoTool.Run(screen, values).Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
