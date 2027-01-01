using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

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

    private const int OverdrivenGuitar = 29;
    private const int Violin = 40;

    private static EditorScreen OpenAtBar(int bar)
    {
        var screen = Open();
        screen.Cursor.GoToBar(bar, 0);
        return screen;
    }

    private static List<double> SoundChangesAt(EditorScreen screen, int bar) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Where(automation => automation.Type == AlphaTab.Model.AutomationType.Instrument).Select(automation => automation.Value)];

    [Fact]
    public void SoundChange_IsInTheToolsMenuTracksGroupWithOneSoundSettingAndNoKey_OkPutsTheChangeAtTheCursorsBar_BackToTheTracksSoundTakesItOff_EachOneUndoStep()
    {
        using var folder = new TempFolder("soundchangetool");
        var screen = OpenAtBar(1);
        string chosen = "Overdriven guitar";
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("sound", chosen));
        var (barLine, line) = Lines(screen, runner, "Sound change…");
        var tool = Tool(EditorAction.SoundChange);

        Assert.Equal(["sound"], tool.Fields.Select(field => field.Key));
        Assert.Equal(["Back to the track's sound", .. InstrumentFamilies.SoundNames], tool.Fields[0].Choices);
        Assert.Equal("", barLine.KeyText);
        Assert.Equal("", line.Shortcut);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(line.Run!().Success);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(screen, 1));
        Assert.Equal("Overdriven guitar", screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        Assert.DoesNotContain((double)OverdrivenGuitar, SoundChangesAt(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        chosen = TrackTools.BackToTrackSound;
        Assert.True(line.Run!().Success);
        Assert.Empty(SoundChangesAt(screen, 1));
        Assert.Equal(2, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(screen, 1));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Empty(SoundChangesAt(screen, 1));
    }

    [Fact]
    public void SoundChange_CancelChangesNothing_AndTheFirstBarADrumTrackAndABarWithoutAChangeAreRefused()
    {
        using var folder = new TempFolder("soundchangerefuse");
        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        var screen = OpenAtBar(1);

        Assert.True(cancelled.Run(Tool(EditorAction.SoundChange), screen).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        var first = OpenAtBar(0);
        var result = TrackTools.RunSoundChange(first, ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Violin"));
        Assert.False(result.Success);
        Assert.Equal("The first bar has the track's own sound: change it with Sound in the track's menu.", result.Message);

        var drums = OpenAtBar(1);
        drums.Score.Tracks[0].Staves[0].IsPercussion = true;
        Assert.Equal("A drum track has no strings, tuning or sound to change.", TrackTools.RunSoundChange(drums, ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Violin")).Message);

        var none = TrackTools.RunSoundChange(screen, ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", TrackTools.BackToTrackSound));
        Assert.Equal((false, "This bar has no sound change."), (none.Success, none.Message));
        Assert.False(TrackTools.RunSoundChange(screen, ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Kazoo")).Success);
        Assert.False(TrackTools.RunSoundChange(screen, ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Drums")).Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void SoundChange_TheDialogOpensWithTheBarsSound_AndTheSentenceSaysWhatTheBarGets()
    {
        var screen = OpenAtBar(1);
        var values = ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", "Violin");

        Assert.Empty(TrackTools.SoundChangeStartWith(screen));
        Assert.Equal("A plays Violin from bar 2 until the next sound change; the name is written above the bar.", TrackTools.SoundChangePreview(screen, values));
        Assert.Equal("Bar 2 has no sound change.", TrackTools.SoundChangePreview(screen, values.With("sound", TrackTools.BackToTrackSound)));

        Assert.True(TrackTools.RunSoundChange(screen, values).Success);
        Assert.Equal([("sound", "Violin")], TrackTools.SoundChangeStartWith(screen));
        Assert.Equal("A goes back to the sound it had before bar 2.", TrackTools.SoundChangePreview(screen, values.With("sound", TrackTools.BackToTrackSound)));
        Assert.Equal("The first bar has the track's own sound: change it with Sound in the track's menu.", TrackTools.SoundChangePreview(OpenAtBar(0), values));
    }

    [Fact]
    public void SoundLine_OfTheTrackMenu_AsksForTheSound_ChangesOnlyThatTrackInOneUndoStep_CancelChangesNothing_AndADrumTrackHasNone()
    {
        var screen = OpenAtBar(0);
        int? answer = Violin;
        var asked = new List<string>();
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, null, null, null, null,
            track => { asked.Add(track.Name); return answer; });
        var line = menu.TrackEntry(EditorMenuBar.SoundLine)!;
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal("Sound…", line.Label);
        Assert.True(line.Run!().Success);
        Assert.Equal(["A"], asked);
        Assert.Equal(Violin, (int)screen.Score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        answer = null;
        Assert.True(line.Run!().Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(25, (int)screen.Score.Tracks[0].PlaybackInfo.Program);

        screen.Score.Tracks[0].Staves[0].IsPercussion = true;
        Assert.Null(menu.TrackEntry(EditorMenuBar.SoundLine));
    }

    [Fact]
    public void NewPart_IsInTheToolsMenuTracksGroupAndTheRightClickWithCtrlShift3_SavesTheSongAndOpensIt_AndTheDemoRefuses()
    {
        using var folder = new TempFolder("newparttool");
        var screen = Open();
        var opened = new List<string>();
        screen.PartTarget = new NewPartTarget(() => folder.Path, new SongSaver(isDemo: false), opened.Add);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => throw new InvalidOperationException("no dialog expected"));
        var (barLine, line) = Lines(screen, runner, "Selection to new song");

        Assert.Empty(Tool(EditorAction.NewPart).Fields);
        Assert.Equal("Ctrl+Shift+3", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+3", line.Shortcut);
        Assert.Equal(EditorAction.NewPart, EditorKeys.Find("D3", true, true)!.Action);
        Assert.Equal(EditorAction.SpellNatural, EditorKeys.Find("D8", true, false)!.Action);
        Assert.Equal(EditorAction.Humanize, EditorKeys.Find("D8", true, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        var result = line.Run!();
        Assert.True(result.Success);
        Assert.Equal("Saved T - bar 1.gp.", result.Message);
        Assert.Equal([Path.Combine(folder.Path, "T - bar 1.gp")], opened);
        Assert.True(File.Exists(opened[0]));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        screen.PartTarget = new NewPartTarget(() => folder.Path, new SongSaver(isDemo: true), opened.Add);
        Assert.False(line.Run!().Success);
        Assert.Single(opened);
        screen.PartTarget = null;
        Assert.False(line.Run!().Success);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewPart_InTheDemo_SaysFirstThatItCannotSave(bool isDemo)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.PartTarget = new NewPartTarget(() => "", new SongSaver(isDemo: isDemo), _ => { });

        // Without a songs folder, and then with nothing selected: both are refused for another reason in the full version.
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        string noFolder = TrackTools.RunNewPart(screen, new ToolValues()).Message;
        screen.Selection.Clear();
        string noSelection = TrackTools.RunNewPart(screen, new ToolValues()).Message;

        Assert.Equal(isDemo, noFolder == SongSaver.DemoMessage);
        Assert.Equal(isDemo, noSelection == SongSaver.DemoMessage);
    }
}
