using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class BendToolTests
{
    // Two quarter notes on the lowest string, then a half-note rest.
    private const string Notes = "\\title \"T\" . :4 5.6 7.6 r.2 |";
    private const int Quarter = 960;

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Bend)!;

    private static IReadOnlyList<PitchWheelPoint> WheelOf(EditorScreen screen, int note) =>
        NotePerformances.Get(ScoreFacts.AllNotes(screen.Score).ElementAt(note))?.Wheel ?? [];

    [Fact]
    public void ANoteTiedToAnotherIsBentOverTheWholeHeldSound_NotJustItsFirstPiece()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 -.6 r.2 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("repeats", "0");

        Assert.True(Tool().Run(screen, values).Success);

        Assert.True(WheelOf(screen, 0).Max(point => point.Tick) > Quarter);
    }

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndOkGivesEachNoteTheCurveAsOneUndoStep_PitchAndRhythmStay()
    {
        var screen = Open();
        var factsBefore = EditTestHelper.NoteFacts(screen.Score);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var values = ToolValues.Defaults(Tool().Fields).With("shape", "Triangle").With("depth", "150");

        Assert.Equal("2 notes get a triangle bend up of 150 cents.", Tool().Preview!(screen, values));
        Assert.Equal("2 notes get an envelope bend down of 150 cents.", Tool().Preview!(screen, values.With("shape", "Envelope").With("direction", "Down")));
        Assert.Equal("2 notes get a sine vibrato of 100 cents.", Tool().Preview!(screen, ToolValues.Defaults(Tool().Fields).With("direction", "Up and down")));
        Assert.True(Tool().Run(screen, values).Success);

        var expected = new PitchWheelPoint[] { new(0, 0), new(Quarter / 2, 768), new(Quarter, 0) };
        Assert.Equal(expected, WheelOf(screen, 0));
        Assert.Equal(expected, WheelOf(screen, 1));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Empty(WheelOf(screen, 0));
        Assert.Empty(WheelOf(screen, 1));
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(screen.Score));
    }

    [Fact]
    public void Dialog_HasNoBendRangeRow_AndADepthOfThreeSemitonesIsAccepted()
    {
        var screen = Open();

        Assert.DoesNotContain(Tool().Fields, field => field.Key == "range");
        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("depth", "300")).Success);
    }

    [Fact]
    public void Run_RefusesAnOutOfRangeDepth_AndTheSameCurveTwice_ChangingNothing()
    {
        var screen = Open();
        var tooDeep = ToolValues.Defaults(Tool().Fields).With("depth", "1601");

        Assert.Equal("The depth is 1 to 1600 cents.", Tool().Run(screen, tooDeep).Message);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);
        Assert.Equal("The selected notes have this bend already.", Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Message);
    }

    [Fact]
    public void Presets_SaveWithOk_LoadWithTheirOwnDepthOrTheDialogsDepth_AndRename()
    {
        using var folder = new TempFolder("bendtool");
        var oldStore = BendTool.Store;
        BendTool.Store = new BendPresetStore(folder.Path);
        try
        {
            var screen = Open();
            var defaults = ToolValues.Defaults(Tool().Fields);

            Assert.True(Tool().Run(screen, defaults.With("presetAction", "Save the settings as the preset").With("presetName", "Slow").With("shape", "Triangle").With("depth", "200")).Success);
            Assert.Equal(1024, WheelOf(screen, 0).Max(point => point.Value));

            var load = defaults.With("presetAction", "Load the saved preset").With("presetName", "slow").With("depth", "50");
            Assert.Equal("2 notes get a triangle bend up of 200 cents.", Tool().Preview!(screen, load));
            Assert.True(Tool().Run(screen, load.With("presetAction", "Load the preset, with this depth")).Success);
            Assert.Equal(256, WheelOf(screen, 0).Max(point => point.Value));

            Assert.True(Tool().Run(screen, defaults.With("presetAction", "Rename the preset").With("presetName", "Slow").With("newName", "Dive")).Success);
            Assert.Equal(["Dive"], BendTool.Store.Names);
            Assert.Equal("There is no saved preset called slow.", Tool().Run(screen, load).Message);
        }
        finally
        {
            BendTool.Store = oldStore;
        }
    }

    [Fact]
    public void BendPresetField_IsADropDownOfTheSavedNames_ThatOnlyTakesASavedName()
    {
        using var folder = new TempFolder("bendpresetfield");
        var oldStore = BendTool.Store;
        BendTool.Store = new BendPresetStore(folder.Path);
        try
        {
            var field = EditorTools.Registry.ForAction(EditorAction.ApplyBendPreset)!.Fields.Single();
            Assert.Equal(ToolFieldKind.Choice, field.Kind);
            Assert.Empty(field.CurrentChoices());
            Assert.NotEqual("", field.Problem(""));

            Assert.Equal("", BendTool.Store.Save("Slow", new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 480)));

            Assert.Equal(["Slow"], field.CurrentChoices());
            Assert.Equal("", field.Problem("Slow"));
            Assert.NotEqual("", field.Problem("Fast"));
        }
        finally
        {
            BendTool.Store = oldStore;
        }
    }

    [Fact]
    public void SavedPresets_LoadPutsEverySettingOfThePresetInTheRows_AndDeleteRemovesIt()
    {
        using var folder = new TempFolder("bendsaved");
        var oldStore = BendTool.Store;
        BendTool.Store = new BendPresetStore(folder.Path);
        try
        {
            var saved = Tool().SavedItems!;
            var defaults = ToolValues.Defaults(Tool().Fields);
            var dive = defaults.With("direction", "Down").With("depth", "150").With("shape", "Saw").With("cycle", "1/8").With("repeats", "3");

            Assert.Equal("", saved.Save("Dive", dive));
            var (loaded, problem) = saved.Load("Dive", defaults);

            Assert.Equal("", problem);
            Assert.All(Tool().Fields.Where(field => !saved.ReplacedKeys.Contains(field.Key)), field => Assert.Equal(dive.Text(field.Key), loaded.Text(field.Key)));
            Assert.Equal("", saved.Delete("dive"));
            Assert.Empty(BendTool.Store.Names);
        }
        finally
        {
            BendTool.Store = oldStore;
        }
    }

    [Fact]
    public void Tool_IsInThePitchBendMenusWithCtrlShiftF7_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("bendmenu");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Bend and vibrato…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == BendTool.Group).Children!.Single(item => item.Label == "Bend and vibrato…");

        Assert.Equal("Ctrl+Shift+F7", barLine.KeyText);
        Assert.Equal(EditorAction.Bend, EditorKeys.Find("F7", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F7", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Empty(WheelOf(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.NotEmpty(WheelOf(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    private const string GuitarAndDrums = "\\title \"T\" . \\track \"G\" :4 5.6 r r r | \\track \"D\" \\instrument percussion :4 42 r r r |";

    private const int CentredWheel = 8192;

    private static SelectedItem FirstBeatOfTrack(int track) => new(new BeatPosition(track, 0, 0, 0, 0), null);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DrumHits_AreLeftAlone_AndNamed(bool isRamp)
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums);
        SelectedItem[] both = [FirstBeatOfTrack(0), FirstBeatOfTrack(1)];
        IEditCommand command = isRamp ? new BendRampCommand(both, 100, 200, RampCurve.Straight, 100) : new BendCommand(both, new BendSettings());

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Skipped 1 beat on a drum track: bar 1, beat 1.", result.Message);
        var drum = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Empty(NotePerformances.Get(drum)?.Wheel ?? []);
        var midi = MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score)));
        Assert.DoesNotContain(midi.GetTimedEvents(), timed => timed.Event is PitchBendEvent bend && (int)bend.Channel == 9 && bend.PitchValue != CentredWheel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyDrumHits_AreRefused(bool isRamp)
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums);
        SelectedItem[] drums = [FirstBeatOfTrack(1)];
        IEditCommand command = isRamp ? new BendRampCommand(drums, 100, 200, RampCurve.Straight, 100) : new BendCommand(drums, new BendSettings());

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.Equal(RollCurveCommand.DrumRefusal, result.Message);
    }

    [Theory]
    [InlineData(EditorAction.Bend, "1 note gets")]
    [InlineData(EditorAction.BendRamp, "1 note goes")]
    public void ThePreview_CountsOnlyTheNotesThatGetACurve(EditorAction action, string start)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(GuitarAndDrums), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 0);
        var tool = EditorTools.Registry.ForAction(action)!;

        Assert.StartsWith(start, tool.Preview!(screen, ToolValues.Defaults(tool.Fields)));
    }
}
