using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Colour notes by and Lane shows windows open on what the roll shows now, which its right-click menu may have changed since the window was last confirmed.</summary>
public sealed class RollViewToolsStartTests
{
    /// <summary>A roll host that does nothing: the tests below only read what it says about its views.</summary>
    private abstract class SilentRoll : IRollViewHost
    {
        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);
    }

    private sealed class ChosenViews : SilentRoll, IRollViewHost
    {
        string IRollViewHost.NoteColourName => "Pitch";

        string IRollViewHost.LaneKindName => "Dynamics";

        int? IRollViewHost.MetronomeVolumePercent => 25;
    }

    private static EditorScreen OpenWithRoll(IRollViewHost? roll)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 |"), "", SongPlace.New, [], []));
        screen.RollView = roll;
        return screen;
    }

    [Fact]
    public void ColourByAndLaneShows_StartWithTheChoiceInForce()
    {
        var screen = OpenWithRoll(new ChosenViews());

        Assert.Equal([(RollViewTools.ColourByKey, "Pitch")], RollViewTools.StartColourBy(screen));
        Assert.Equal([(RollViewTools.LaneShowsKey, "Dynamics")], RollViewTools.StartLaneShows(screen));
    }

    [Fact]
    public void ColourByAndLaneShows_KeepTheSavedValuesWhenTheRollSaysNothing()
    {
        Assert.Empty(RollViewTools.StartColourBy(OpenWithRoll(null)));
        Assert.Empty(RollViewTools.StartLaneShows(OpenWithRoll(new ChosenViewsSilent())));
    }

    private sealed class ChosenViewsSilent : SilentRoll;

    [Fact]
    public void MetronomeVolume_OpensOnTheVolumeInForce()
    {
        using var folder = new TempFolder("metronomestart");
        string? shown = null;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            shown = request.Values.Text(RollViewTools.VolumeKey);
            return null;
        });

        runner.Run(EditorTools.Registry.ForId("metronome-volume")!, OpenWithRoll(new ChosenViews()));

        Assert.Equal("25", shown);
        Assert.Contains("int? IRollViewHost.MetronomeVolumePercent => host.MetronomeVolumePercent;", AppSource.File("ViewModels", "PianoRollViewModel.Play.cs"), StringComparison.Ordinal);
    }
}
