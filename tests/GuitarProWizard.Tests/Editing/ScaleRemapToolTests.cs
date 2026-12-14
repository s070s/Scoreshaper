using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ScaleRemapToolTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar (the notes of C major, so the song key is C), then C3 B2 A2 G2.
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RemapScale)!;

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    [Fact]
    public void Dialog_StartsOnTheSongKeyMajorToNaturalMinor_AndEveryDefaultIsGood()
    {
        Assert.All(ScaleRemapTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("Song key", defaults.Text("sourceScale"));
        Assert.Equal("Natural Minor", defaults.Text("targetScale"));
        Assert.Equal("Song key", defaults.Text("sourceRoot"));
    }

    [Theory]
    [InlineData("Automatic", new[] { 43, 46, 46, 48 })]
    [InlineData("Nearest note", new[] { 43, 46, 46, 48 })]
    [InlineData("Step by step", new[] { 41, 43, 46, 48 })]
    public void MatchNotesBy_ChoosesHowNotesFindTheirPlaceInAScaleOfAnotherSize(string match, int[] expected)
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        // G2 A2 B2 C3 from C major to C minor pentatonic (C Eb F G Bb).
        var values = ToolValues.Defaults(Tool().Fields).With("sourceRoot", "C").With("targetScale", "Minor Pentatonic").With("targetRoot", "C").With("match", match);

        Assert.Equal("Automatic", ToolValues.Defaults(Tool().Fields).Text("match"));
        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal(expected, PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Run_RemapsFromTheSongKeyInOneUndoStep_AndUndoPutsTheNotesBack()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("2 notes change pitch.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal([43, 44, 46, 48], PitchesOfBar(screen, 0));
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 1));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Run_UsesTheChosenScalesRootsAndRule()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        // C major to D major with the notes outside C major kept: every note two semitones up.
        var values = ToolValues.Defaults(Tool().Fields).With("sourceRoot", "C").With("targetScale", "Major").With("targetRoot", "D").With("rule", "Keep");

        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal([45, 47, 49, 50], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void RootLists_ShowBothSpellingsOfABlackKey_AndSavedSettingsStillRead()
    {
        var root = Tool().Fields.Single(field => field.Key == "targetRoot");
        var screen = Open(InC);
        SelectBar(screen, 0);

        Assert.Contains("A#/Bb", root.Choices!);
        Assert.DoesNotContain("A#", root.Choices!);
        Assert.Equal("A#/Bb", root.ShownTextOf("pitch-class-10"));
        Assert.Equal("pitch-class-10", root.SavedTextOf("A#/Bb"));
        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("sourceRoot", "C").With("targetScale", "Major").With("targetRoot", "A#/Bb").With("rule", "Keep")).Success);
        Assert.NotEqual([43, 45, 47, 48], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Tool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftM_OkRemapsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("scaleremap");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Remap to Scale...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Pitch").Children!.Single(item => item.Label == "Remap to Scale...");

        Assert.Equal("Ctrl+Shift+M", barLine.KeyText);
        Assert.Equal(EditorAction.RemapScale, EditorKeys.Find("M", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+M", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([43, 44, 46, 48], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Run_NamesTheBeatsItSkipped()
    {
        // E2 would become E-flat 2, below the lowest string: that beat stays, the A2 beat still changes.
        var screen = Open("\\title \"R\" . :4 0.6 5.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("sourceRoot", "C").With("targetRoot", "C"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 3 beats with a note that cannot be played there: bar 1 beat 1, bar 1 beat 3, bar 1 beat 4. Choose a smaller step or another octave, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal([40, 44, 40, 40], PitchesOfBar(screen, 0));
    }
}
