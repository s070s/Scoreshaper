using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class TransposeToolTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar, then C3 B2 A2 G2.
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Transpose)!;

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    [Fact]
    public void Dialog_StartsOnOneSemitoneUp_AndEveryDefaultIsGood()
    {
        Assert.All(TransposeTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal(0, defaults.Int("octaves"));
        Assert.Equal(1, defaults.Int("semitones"));
    }

    [Fact]
    public void Run_MovesByOctavesPlusSemitonesInOneUndoStep_AndUndoPutsTheNotesBack()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("octaves", "1").With("semitones", "-1");

        Assert.Equal("4 notes move 11 semitones up.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal(KeyStays, result.Message);
        Assert.Equal([54, 56, 58, 59], PitchesOfBar(screen, 0));
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 1));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private const string KeyStays = "The key signature is still C/Am; Bar key signature changes it.";

    [Fact]
    public void Run_OfAllTheMusicOfItsBars_SaysThatTheKeySignatureStays_AndChangesNone()
    {
        var screen = Open(InC);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("semitones", "2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(KeyStays, result.Message);
        Assert.All(screen.Score.MasterBars, bar => Assert.Equal(0, (int)bar.KeySignature));
    }

    [Theory]
    [InlineData(InC, "12", true)]
    [InlineData(InC, "2", false)]
    [InlineData("\\title \"R\" . \\track \"A\" :4 3.6 5.6 7.6 8.6 | \\track \"B\" :4 3.6 5.6 7.6 8.6 |", "2", true)]
    [InlineData("\\title \"R\" . :4 0.6 5.6 7.6 8.6 |", "-2", true)]
    public void Run_OfAPartOfTheMusic_OrByOctaves_SaysNothingAboutTheKey(string song, string semitones, bool selectsWholeBar)
    {
        var screen = Open(song);
        if (selectsWholeBar)
        {
            SelectBar(screen, 0);
        }
        else
        {
            screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
        }

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("semitones", semitones));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("key signature", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_MovesDownByOctaves_AndNothingChangesAtZero()
    {
        var screen = Open("\\title \"R\" . :4 12.6 0.6 0.6 0.6 |");
        SelectBar(screen, 0);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("octaves", "-1").With("semitones", "0")).Success);
        Assert.Equal([40, 40, 40, 40], PitchesOfBar(screen, 0));

        var none = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("semitones", "0"));
        Assert.False(none.Success);
        Assert.Equal("No selected note changes with this amount.", none.Message);
    }

    [Fact]
    public void Tool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftJ_OkMovesAndCancelChangesNothing()
    {
        using var folder = new TempFolder("transposetool");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Transpose…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Pitch").Children!.Single(item => item.Label == "Transpose…");

        Assert.Equal("Ctrl+Shift+J", barLine.KeyText);
        Assert.Equal(EditorAction.Transpose, EditorKeys.Find("J", true, true)!.Action);
        Assert.Equal(EditorAction.Follow, EditorKeys.Find("J", true, false)!.Action);
        Assert.Equal("Ctrl+Shift+J", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([44, 46, 48, 49], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Run_NamesTheBeatsItSkipped()
    {
        // E2 five semitones down is below the lowest string: those beats stay, the A2 beat still moves to E2.
        var screen = Open("\\title \"R\" . :4 0.6 5.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("semitones", "-5"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 3 beats with a note that cannot be played there: bar 1, beat 1; bar 1, beat 3; bar 1, beat 4. Choose a smaller step or another octave, or a track whose strings reach that pitch. "
            + "These beats keep their old notes and now sound in the old key. To play a whole track lower or higher, change its tuning in Details and choose Keep the frets.", result.Message);
        Assert.Equal([40, 40, 40, 40], PitchesOfBar(screen, 0));
    }
}
