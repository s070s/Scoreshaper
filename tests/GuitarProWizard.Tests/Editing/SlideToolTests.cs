using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SlideToolTests
{
    // Two notes on the lowest string, then a half-note rest.
    private const string Notes = "\\title \"T\" . :4 5.6 7.6 r.2 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Slides)!;

    private static Note FirstNote(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndOkSetsTheSlideFromTheSettingsAsOneUndoStep()
    {
        Assert.All(SlideTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("kind", "Slide out up");

        Assert.Equal("2 notes get the slide out up (a shift or legato slide needs a note after it on the string).", Tool().Preview!(screen, values));
        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal(SlideOutType.OutUp, FirstNote(screen).SlideOutType);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(SlideOutType.None, FirstNote(screen).SlideOutType);
    }

    [Fact]
    public void Tool_IsInTheTechniquesMenusWithCtrlShiftF6_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("slidetool");
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Slides...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ArpeggioTool.Group).Children!.Single(item => item.Label == "Slides...");

        Assert.Equal("Ctrl+Shift+F6", barLine.KeyText);
        Assert.Equal(EditorAction.Slides, EditorKeys.Find("F6", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F6", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(SlideOutType.None, FirstNote(screen).SlideOutType);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(SlideOutType.Shift, FirstNote(screen).SlideOutType);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
