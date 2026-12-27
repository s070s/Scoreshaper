using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class ArpeggioToolTests
{
    // A half-note chord of E2, B2 and E3, then two quarter notes.
    private const string WithChord = "\\title \"A\" . :4 (0.6 2.5 2.4).2 3.6.4 5.6.4 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Arpeggio)!;

    private static List<Beat> Beats(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    [Fact]
    public void Dialog_StartsOnUpInEighths_AndEveryDefaultIsGood()
    {
        Assert.All(ArpeggioTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var seed = ArpeggioTool.Fields.Single(field => field.Key == HumanizeNotes.SeedKey);
        Assert.False(seed.IsShown(ToolValues.Defaults(ArpeggioTool.Fields)));
        Assert.False(seed.IsShown(ToolValues.Defaults(ArpeggioTool.Fields).With("pattern", "Custom")));
        Assert.True(seed.IsShown(ToolValues.Defaults(ArpeggioTool.Fields).With("pattern", "Random")));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("Up", defaults.Text("pattern"));
        Assert.Equal("1/8", defaults.Text("subdivision"));
        Assert.Equal((80, 1), (defaults.Int("gate"), defaults.Int("octaves")));
        Assert.Equal("Custom order: type note numbers from 1 to 12, such as 1 3 2 4.", Tool().Fields.Single(field => field.Key == "custom").Problem("1 x"));
    }

    [Fact]
    public void Run_TurnsTheChordIntoAnArpeggioFromTheDialogSettings_InOneUndoStep()
    {
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("pattern", "Down").With("subdivision", "1/8");

        Assert.Equal("1 chord becomes an arpeggio of 1/8 notes, down.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([52, 47, 40, 52], Beats(screen).Take(4).Select(beat => (int)beat.Notes[0].RealValue));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(3, Beats(screen).Count);
        Assert.Equal(3, Beats(screen)[0].Notes.Count);
    }

    [Fact]
    public void Tool_IsInTheTechniquesMenusWithCtrlShiftF2_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("arpeggiotool");
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Chord to arpeggio…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ArpeggioTool.Group).Children!.Single(item => item.Label == "Chord to arpeggio…");

        Assert.Equal("Ctrl+Shift+F2", barLine.KeyText);
        Assert.Equal(EditorAction.Arpeggio, EditorKeys.Find("F2", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F2", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(3, Beats(screen).Count);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(6, Beats(screen).Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    private const string SixNotes = "\\title \"A\" . :4 (0.6 2.5 2.4 1.3 0.2 0.1) r r r |";
    private const string SixNotesTwice = "\\title \"A\" . :4 (0.6 2.5 2.4 1.3 0.2 0.1) (0.6 2.5 2.4 1.3 0.2 0.1) r r |";
    private const string OneTooShort = "1 chord is too short to play all its notes: choose a shorter note length.";

    private static (string Preview, string Result) ArpeggioOfBar(string song, params (string Key, string Value)[] changes)
    {
        var screen = Open(song);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = changes.Aggregate(ToolValues.Defaults(Tool().Fields), (current, change) => current.With(change.Key, change.Value));
        string preview = ArpeggioTool.Preview(screen, values);
        var result = ArpeggioTool.Run(screen, values);
        Assert.True(result.Success, result.Message);
        return (preview, result.Message);
    }

    [Theory]
    [InlineData("Up", "1/16")]
    [InlineData("Down", "1/16")]
    [InlineData("Up-Down", "1/16")]
    [InlineData("Down-Up", "1/16")]
    [InlineData("Random", "1/16")]
    public void AChordTooShortForAllItsNotes_IsSaidUnderTheSettingsAndInTheResult(string pattern, string length)
    {
        var (preview, result) = ArpeggioOfBar(SixNotes, ("pattern", pattern), ("subdivision", length));

        Assert.EndsWith(OneTooShort, preview);
        Assert.Contains(OneTooShort, result);
    }

    [Theory]
    [InlineData("Up", "1/32")]
    [InlineData("Custom", "1/16")]
    public void RoomForEveryNote_OrACustomOrder_SaysNothingOfIt(string pattern, string length)
    {
        var (preview, result) = ArpeggioOfBar(SixNotes, ("pattern", pattern), ("subdivision", length));

        Assert.DoesNotContain("too short", preview);
        Assert.DoesNotContain("too short", result);
    }

    private static int? Length(Beat beat) => NotePerformances.Get(beat.Notes[0])?.LengthTicks;

    [Fact]
    public void AQuarterChord_WithTheStartSettings_GivesTwoEighthsThatSoundEightyPercent_AndUndoTakesThemBack()
    {
        var screen = Open(":4 (0.6 2.5) r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.Equal([Duration.Eighth, Duration.Eighth], Beats(screen).Take(2).Select(beat => beat.Duration));
        Assert.Equal([384, 384], Beats(screen).Take(2).Select(Length));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TwoOctaves_PlayTheChordAgainAnOctaveHigher()
    {
        var screen = Open(":2 (0.6 2.5 1.4) r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("subdivision", "1/16").With("octaves", "2").With("gate", "100");

        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([40, 47, 51, 52, 59, 63, 40, 47], Beats(screen).Take(8).Select(beat => (int)beat.Notes[0].RealValue));
        Assert.All(Beats(screen).Take(8).Select(Length), Assert.Null);
    }

    [Fact]
    public void ANoteNoStringCanPlayAnOctaveUp_IsLeftOutAndNamed()
    {
        var screen = Open(":2 (0.6 22.1) r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("octaves", "2");

        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Left out 1 note the strings cannot play: D7.", result.Message);
        Assert.Equal([40, 86, 52, 40], Beats(screen).Take(4).Select(beat => (int)beat.Notes[0].RealValue));
    }

    [Fact]
    public void AChordShorterThanTwoNotes_IsToldWhichNoteLengthToChoose()
    {
        var screen = Open(":8 (0.6 2.5) r r r r r r r |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields));

        Assert.False(result.Success);
        Assert.EndsWith("Choose Note length 1/16 for a chord this short.", result.Message);
    }

    [Fact]
    public void ArpeggioSettingsSavedBeforeGateAndOctaves_StillGiveWholeNotesInOneOctave()
    {
        using var folder = new TempFolder("arpeggiobefore");
        File.WriteAllText(Path.Combine(folder.Path, "tool-settings.json"), "{\"arpeggio\":{\"subdivision\":\"sixteenth\"}}");

        var saved = new ToolSettingsStore(folder.Path).Load(Tool());
        var neverUsed = new ToolSettingsStore(Path.Combine(folder.Path, "none")).Load(Tool());

        Assert.Equal((100, 1), (saved.Int("gate"), saved.Int("octaves")));
        Assert.Equal((80, 1), (neverUsed.Int("gate"), neverUsed.Int("octaves")));
    }

    [Fact]
    public void AnArpeggioPatternSavedBeforeGateAndOctaves_AndTheReadyOnes_KeepWholeNotesInOneOctave()
    {
        var old = PatternLibraryTool.Store;
        using var folder = new TempFolder("arpeggiooldpattern");
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            var settings = new Dictionary<string, string> { ["pattern"] = "up" };
            Assert.Equal("", PatternLibraryTool.Store.Save(new LibraryPattern("Old", "Arpeggios", PatternKinds.Arpeggio, settings)));

            var loaded = ArpeggioTool.Saved.Load("Old", ToolValues.Defaults(ArpeggioTool.Fields).With("octaves", "3")).Values;

            Assert.Equal((100, 1), (loaded.Int("gate"), loaded.Int("octaves")));
            Assert.All(BuiltInPatterns.All.Where(pattern => pattern.Kind == PatternKinds.Arpeggio),
                pattern => Assert.Equal(("100", "1"), (pattern.Settings["gate"], pattern.Settings["octaves"])));
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void TwoShortChords_AreCountedTogether()
    {
        var (preview, _) = ArpeggioOfBar(SixNotesTwice);

        Assert.EndsWith("2 chords are too short to play all their notes: choose a shorter note length.", preview);
    }
}
