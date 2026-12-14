using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ArpeggioToolTests
{
    // A half-note chord of E2, B2 and E3, then two quarter notes.
    private const string WithChord = "\\title \"A\" . :4 (0.6 2.5 2.4).2 3.6.4 5.6.4 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Arpeggio)!;

    private static List<Beat> Beats(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    [Fact]
    public void Dialog_StartsOnUpInSixteenths_AndEveryDefaultIsGood()
    {
        Assert.All(ArpeggioTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var seed = ArpeggioTool.Fields.Single(field => field.Key == HumanizeNotes.SeedKey);
        Assert.False(seed.IsShown(ToolValues.Defaults(ArpeggioTool.Fields)));
        Assert.False(seed.IsShown(ToolValues.Defaults(ArpeggioTool.Fields).With("pattern", "Custom")));
        Assert.True(seed.IsShown(ToolValues.Defaults(ArpeggioTool.Fields).With("pattern", "Random")));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("Up", defaults.Text("pattern"));
        Assert.Equal("Sixteenth", defaults.Text("subdivision"));
        Assert.Equal("Custom order: type note numbers from 1 to 12, such as 1 3 2 4.", Tool().Fields.Single(field => field.Key == "custom").Problem("1 x"));
    }

    [Fact]
    public void Run_TurnsTheChordIntoAnArpeggioFromTheDialogSettings_InOneUndoStep()
    {
        var screen = Open(WithChord);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("pattern", "Down").With("subdivision", "Eighth");

        Assert.Equal("1 chord becomes an arpeggio of eighth notes, down.", Tool().Preview!(screen, values));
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

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Chord to arpeggio...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ArpeggioTool.Group).Children!.Single(item => item.Label == "Chord to arpeggio...");

        Assert.Equal("Ctrl+Shift+F2", barLine.KeyText);
        Assert.Equal(EditorAction.Arpeggio, EditorKeys.Find("F2", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F2", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(3, Beats(screen).Count);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(10, Beats(screen).Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
