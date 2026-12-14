using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class StrumToolTests
{
    // A half-note chord of E2, B2 and E3, then two quarter notes.
    private const string WithChord = "\\title \"S\" . :4 (0.6 2.5 2.4).2 3.6.4 5.6.4 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Strum)!;

    private static List<Beat> Beats(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    [Fact]
    public void Dialog_StartsOnAMediumDownstrokeWithNoRhythm_AndEveryDefaultIsGood()
    {
        Assert.All(StrumTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("Downstroke", defaults.Text("direction"));
        Assert.Equal("Medium", defaults.Text("speed"));
        Assert.Equal("", defaults.Text("rhythm"));
        Assert.StartsWith("Strum rhythm:", Tool().Fields.Single(field => field.Key == "rhythm").Problem("-D"), StringComparison.Ordinal);
    }

    [Fact]
    public void Rhythm_CallsTheDashAHold_AndAHoldMakesTheStrumBeforeItTwiceAsLongWithNoRest()
    {
        Assert.Equal("Strum rhythm (D down, U up, - hold, > accent; none = one strum)", Tool().Fields.Single(field => field.Key == "rhythm").Label);
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("rhythm", "D-D-"));

        Assert.True(result.Success, result.Message);
        var beats = Beats(screen);
        Assert.Equal([Duration.Quarter, Duration.Quarter], beats.Take(2).Select(beat => beat.Duration));
        Assert.All(beats, beat => Assert.False(beat.IsEmpty));
    }

    [Fact]
    public void Run_SetsTheBrush_ThenAPatternFromTheDialog_EachAsOneUndoStep()
    {
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var brush = ToolValues.Defaults(Tool().Fields).With("direction", "Upstroke").With("speed", "Slow").With("ring", "On");

        Assert.Equal("1 chord gets an upstroke, let ring on.", Tool().Preview!(screen, brush));
        Assert.True(Tool().Run(screen, brush).Success);
        Assert.Equal(BrushType.BrushUp, Beats(screen)[0].BrushType);
        Assert.Equal(StrumSettings.SlowTicks, (int)Beats(screen)[0].BrushDuration);
        Assert.True(Beats(screen)[0].Notes[0].IsLetRing);

        var pattern = ToolValues.Defaults(Tool().Fields).With("rhythm", "D-DU-UDU");
        Assert.Equal("1 chord gets the rhythm D-DU-UDU.", Tool().Preview!(screen, pattern));
        Assert.True(Tool().Run(screen, pattern).Success);
        Assert.Equal(8, Beats(screen).Count);
        Assert.Equal(2, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(3, Beats(screen).Count);
    }

    [Fact]
    public void Speed_ShowsOnlyForARhythmOrADownOrUpstroke_AndThePreviewIsWordedForEachChoice()
    {
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var speed = Tool().Fields.Single(field => field.Key == "speed");
        var defaults = ToolValues.Defaults(Tool().Fields);

        Assert.True(speed.IsShown(defaults));
        Assert.True(speed.IsShown(defaults.With("direction", "Upstroke")));
        Assert.False(speed.IsShown(defaults.With("direction", "No brush")));
        Assert.False(speed.IsShown(defaults.With("direction", "Keep the brush")));
        Assert.True(speed.IsShown(defaults.With("direction", "Keep the brush").With("rhythm", "D-DU")));

        Assert.Equal("1 chord gets no brush.", Tool().Preview!(screen, defaults.With("direction", "No brush")));
        Assert.Equal("1 chord keeps its brush.", Tool().Preview!(screen, defaults.With("direction", "Keep the brush")));

        // Only single notes selected: Let ring is the whole change.
        screen.Selection.SelectBeat(Beats(screen)[1]);
        screen.Selection.Toggle(Beats(screen)[2]);
        Assert.Equal("Let ring is set on 2 notes.", Tool().Preview!(screen, defaults.With("ring", "On")));
    }

    [Fact]
    public void Tool_IsInTheTechniquesMenusWithCtrlShiftF3_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("strumtool");
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Chord to Strum...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ArpeggioTool.Group).Children!.Single(item => item.Label == "Chord to Strum...");

        Assert.Equal("Ctrl+Shift+F3", barLine.KeyText);
        Assert.Equal(EditorAction.Strum, EditorKeys.Find("F3", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F3", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(BrushType.None, Beats(screen)[0].BrushType);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(BrushType.BrushDown, Beats(screen)[0].BrushType);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
