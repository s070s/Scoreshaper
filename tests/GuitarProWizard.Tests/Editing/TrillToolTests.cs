using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class TrillToolTests
{
    // A5 on the lowest string, then a half-note rest.
    private const string Notes = "\\title \"T\" . :4 5.6 r r r |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Trill)!;

    private static Note FirstNote(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndOkSetsTheTrillFromTheSettingsAsOneUndoStep()
    {
        Assert.All(TrillTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("second", "Chosen fret").With("fret", "9").With("speed", "Sixteenth");

        Assert.Equal("1 note becomes a trill with the note on fret 9, in sixteenth notes.", Tool().Preview!(screen, values));
        // Each choice has its own sentence, with no bracket about beats found only when OK runs.
        Assert.Equal("1 note becomes a trill with the note a semitone up, in thirty-second notes.", Tool().Preview!(screen, ToolValues.Defaults(Tool().Fields).With("second", "Semitone up")));
        Assert.Equal("1 note becomes a trill with the next scale note down, in sixty-fourth notes.", Tool().Preview!(screen, ToolValues.Defaults(Tool().Fields).With("second", "Scale step down").With("speed", "Sixty-fourth")));
        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal(49, FirstNote(screen).TrillValue);
        Assert.Equal(Duration.Sixteenth, FirstNote(screen).TrillSpeed);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.False(FirstNote(screen).IsTrill);
    }

    [Fact]
    public void Tool_IsInTheTechniquesMenusWithCtrlShiftF4_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("trilltool");
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "To Trill...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ArpeggioTool.Group).Children!.Single(item => item.Label == "To Trill...");

        Assert.Equal("Ctrl+Shift+F4", barLine.KeyText);
        Assert.Equal(EditorAction.Trill, EditorKeys.Find("F4", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F4", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.False(FirstNote(screen).IsTrill);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.True(FirstNote(screen).IsTrill);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
