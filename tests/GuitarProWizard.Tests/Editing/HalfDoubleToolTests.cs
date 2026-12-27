using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class HalfDoubleToolTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | r.1 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.HalfDouble)!;

    private static List<int> Durations(EditorScreen screen, int bar) => [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => (int)beat.Duration)];

    [Fact]
    public void HalfDouble_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("Every selected length doubles; the music after the selection in the same tracks moves later.", Tool().Preview!(screen, defaults));
        Assert.Equal("Every selected length halves; the music after the selection in the same tracks moves earlier.", Tool().Preview!(screen, defaults.With("change", "Double time (half as long)")));
    }

    [Fact]
    public void HalfDouble_OkDoublesOrHalvesTheSelectedLengths()
    {
        var half = Open();
        var doubled = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);

        Assert.True(Tool().Run(half, defaults).Success);
        Assert.True(Tool().Run(doubled, defaults.With("change", "Double time (half as long)")).Success);

        Assert.Equal([2, 2], Durations(half, 0));
        Assert.Equal([2, 2], Durations(half, 1));
        Assert.Equal([8, 8, 8, 8, 2], Durations(doubled, 0));
        Assert.Equal([2, 2], Durations(doubled, 1));
    }

    [Fact]
    public void HalfDouble_IsInTheToolsMenuAndTheRightClickWithCtrlShiftV_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("halfdoubletool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Half/double time…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == QuantizeTool.Group).Children!.Single(item => item.Label == "Half/double time…");

        Assert.Equal("Ctrl+Shift+V", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+V", line.Shortcut);
        Assert.Equal(EditorAction.HalfDouble, EditorKeys.Find("V", true, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
