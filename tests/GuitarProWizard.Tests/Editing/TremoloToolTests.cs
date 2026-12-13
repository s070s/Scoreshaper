using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class TremoloToolTests
{
    // A quarter note, then a half-note rest and a quarter rest.
    private const string Notes = "\\title \"T\" . :4 5.6 r.2 r.4 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Tremolo)!;

    private static Beat FirstBeat(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndOkSetsTheTremoloFromTheSettingsAsOneUndoStep()
    {
        Assert.All(TremoloTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("speed", "Thirty-second");

        Assert.Equal("1 beat gets tremolo picking in thirty-second notes (a beat as short as that speed is only found when OK runs).", Tool().Preview!(screen, values));
        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal(Duration.ThirtySecond, FirstBeat(screen).TremoloSpeed);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.False(FirstBeat(screen).IsTremolo);
    }

    [Fact]
    public void Tool_IsInTheTechniquesMenusWithCtrlShiftF5_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("tremolotool");
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Convert to Tremolo...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ArpeggioTool.Group).Children!.Single(item => item.Label == "Convert to Tremolo...");

        Assert.Equal("Ctrl+Shift+F5", barLine.KeyText);
        Assert.Equal(EditorAction.Tremolo, EditorKeys.Find("F5", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F5", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.False(FirstBeat(screen).IsTremolo);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.True(FirstBeat(screen).IsTremolo);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
