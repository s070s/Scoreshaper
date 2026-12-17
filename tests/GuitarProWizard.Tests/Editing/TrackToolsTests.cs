using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class TrackToolsTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static (MenuBarItem BarLine, MenuEntry Line) Lines(EditorScreen screen, ToolRunner runner, string label)
    {
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == label);
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        return (barLine, tools.Children!.Single(group => group.Label == TrackTools.Group).Children!.Single(item => item.Label == label));
    }

    [Fact]
    public void NewTrack_IsInTheToolsMenuTracksGroupAndTheRightClickWithCtrlShiftN_HasNoDialog_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("newtracktool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => throw new InvalidOperationException("no dialog expected"));
        var (barLine, line) = Lines(screen, runner, "New track");

        Assert.Empty(Tool(EditorAction.NewTrack).Fields);
        Assert.Equal("Ctrl+Shift+N", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+N", line.Shortcut);
        Assert.Equal(EditorAction.NewTrack, EditorKeys.Find("N", true, true)!.Action);
        Assert.Equal(EditorAction.SpellFlat, EditorKeys.Find("D7", true, false)!.Action);
        Assert.Equal(EditorAction.CompressVelocity, EditorKeys.Find("D7", true, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(line.Run!().Success);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Single(screen.Score.Tracks);
    }

    [Fact]
    public void NewPart_IsInTheToolsMenuTracksGroupAndTheRightClickWithCtrlShift3_SavesTheSongAndOpensIt_AndTheDemoRefuses()
    {
        using var folder = new TempFolder("newparttool");
        var screen = Open();
        var opened = new List<string>();
        screen.PartTarget = new NewPartTarget(() => folder.Path, new SongSaver(isDemo: false), opened.Add);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => throw new InvalidOperationException("no dialog expected"));
        var (barLine, line) = Lines(screen, runner, "New part");

        Assert.Empty(Tool(EditorAction.NewPart).Fields);
        Assert.Equal("Ctrl+Shift+3", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+3", line.Shortcut);
        Assert.Equal(EditorAction.NewPart, EditorKeys.Find("D3", true, true)!.Action);
        Assert.Equal(EditorAction.SpellNatural, EditorKeys.Find("D8", true, false)!.Action);
        Assert.Equal(EditorAction.Humanize, EditorKeys.Find("D8", true, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        var result = line.Run!();
        Assert.True(result.Success);
        Assert.Equal("Saved T part.gp.", result.Message);
        Assert.Equal([Path.Combine(folder.Path, "T part.gp")], opened);
        Assert.True(File.Exists(opened[0]));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        screen.PartTarget = new NewPartTarget(() => folder.Path, new SongSaver(isDemo: true), opened.Add);
        Assert.False(line.Run!().Success);
        Assert.Single(opened);
        screen.PartTarget = null;
        Assert.False(line.Run!().Success);
    }
}
