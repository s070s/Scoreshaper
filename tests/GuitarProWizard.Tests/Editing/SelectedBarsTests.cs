using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Tools that work on bars leave the bars between the selected ones alone (R5-F07-001), and Clean up reaches every selected track (R5-F17-001).</summary>
public class SelectedBarsTests
{
    private const string FourNotes = "0.6 2.6 3.6 5.6";
    private const string SixBars = "\\title \"T\" . :4 " + FourNotes + " | " + FourNotes + " | " + FourNotes + " | " + FourNotes + " | " + FourNotes + " | " + FourNotes + " |";
    private const string RestInTheMiddle = "\\title \"T\" . :4 " + FourNotes + " | " + FourNotes + " | r.1 | :4 " + FourNotes + " |";
    private const string TwoTracks = "\\title \"T\" . \\track \"A\" :4 " + FourNotes + " | " + FourNotes + " | \\track \"B\" :4 " + FourNotes + " | " + FourNotes + " |";
    private const string Between = "Bars 3 and 4 lie between the selected bars but are not selected. Select bars in a row first.";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static void SelectNotesOfBars(EditorScreen screen, params int[] bars) =>
        screen.Selection.SelectNotes(bars.SelectMany(bar => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats).SelectMany(beat => beat.Notes).ToList());

    [Theory]
    [InlineData("join")]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("copy")]
    [InlineData("euclid")]
    [InlineData("delete")]
    public void ToolOnBarsThatAreNotInARow_IsRefused_AndTheSongStays(string tool)
    {
        var screen = Open(SixBars);
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        SelectNotesOfBars(screen, 1, 4);
        var before = EditTestHelper.SavedContent(screen.Score);
        var none = ToolValues.Defaults([]);
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));

        var result = tool switch
        {
            "join" => BarTools.JoinRun(screen, none),
            "add" => VoiceTool.AddRun(screen, none),
            "remove" => VoiceTool.RemoveRun(screen, ToolValues.Defaults(VoiceTool.Fields)),
            "copy" => VoiceMoveTool.CopyRun(screen, ToolValues.Defaults(VoiceMoveTool.Fields)),
            "euclid" => EuclidTool.Run(screen, ToolValues.Defaults(EuclidTool.Fields)),
            _ => menu.Items(MenuTarget.Bar).First(entry => entry.Label.StartsWith("Delete bar", StringComparison.Ordinal)).Run!(),
        };

        Assert.False(result.Success);
        Assert.Equal(Between, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Generator_OverABoxWithABarOfRests_StillWorks()
    {
        var screen = Open(RestInTheMiddle);
        SelectNotesOfBars(screen, 1, 3);

        var result = EuclidTool.Run(screen, ToolValues.Defaults(EuclidTool.Fields));

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void CleanUp_CleansEverySelectedTrack_AndUndoesInOneStep()
    {
        var screen = Open(TwoTracks);
        var beats = Beats(screen.Score).ToList();
        beats.ForEach(beat => beat.BeamingMode = BeatBeamingMode.ForceSplitToNext);
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 1);

        var result = CleanUpTool.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.All(Beats(screen.Score), beat => Assert.Equal(BeatBeamingMode.Auto, beat.BeamingMode));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void CleanUp_LeavesTheBarsBetweenTheSelectedOnes()
    {
        var screen = Open(SixBars);
        Beats(screen.Score).ToList().ForEach(beat => beat.BeamingMode = BeatBeamingMode.ForceSplitToNext);
        SelectNotesOfBars(screen, 1, 4);

        var result = CleanUpTool.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        Assert.All(bars[2].Voices[0].Beats, beat => Assert.Equal(BeatBeamingMode.ForceSplitToNext, beat.BeamingMode));
        Assert.All(bars[4].Voices[0].Beats, beat => Assert.Equal(BeatBeamingMode.Auto, beat.BeamingMode));
    }

    [Fact]
    public void DeleteEmptyRests_ReachesTheSecondTrack()
    {
        var screen = Open(TwoTracks);
        screen.Selection.SelectBars(screen.Score, 1, 1, 0, 1);
        Assert.True(VoiceTool.AddRun(screen, ToolValues.Defaults([])).Success);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 1);

        var result = VoiceTool.DeleteEmptyRestsRun(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.All(screen.Score.Tracks[1].Staves[0].Bars, bar => Assert.Single(bar.Voices));
    }

    [Fact]
    public void CleanUp_OnAPiano_CleansBothStaves_AndUndoesInOneStep()
    {
        var screen = LowerStaffSongs.OpenPiano();
        Beats(screen.Score).ToList().ForEach(beat => beat.BeamingMode = BeatBeamingMode.ForceSplitToNext);
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = CleanUpTool.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.All(Beats(screen.Score), beat => Assert.Equal(BeatBeamingMode.Auto, beat.BeamingMode));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void DeleteEmptyRests_OnAPiano_ReachesBothStaves_AndUndoesInOneStep()
    {
        var screen = LowerStaffSongs.OpenPiano();
        foreach (var staff in screen.Score.Tracks[0].Staves)
        {
            Assert.True(new AddVoiceCommand(new BeatPosition(0, (int)staff.Index, 0, 0, 0), 2).Apply(screen.Score).Success);
        }

        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = VoiceTool.DeleteEmptyRestsRun(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.All(screen.Score.Tracks[0].Staves.SelectMany(staff => staff.Bars), bar => Assert.Single(bar.Voices));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void CleanUp_OfTheSecondTrack_LeavesTheFirstAlone()
    {
        var screen = Open(TwoTracks);
        Beats(screen.Score).ToList().ForEach(beat => beat.BeamingMode = BeatBeamingMode.ForceSplitToNext);
        screen.Selection.SelectBars(screen.Score, 1, 1, 0, 1);

        Assert.True(CleanUpTool.Run(screen, ToolValues.Defaults([])).Success);

        Assert.All(screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats), beat => Assert.Equal(BeatBeamingMode.ForceSplitToNext, beat.BeamingMode));
    }

    [Fact]
    public void Arrange_OverABarWithNotesThatIsNotSelected_IsRefused()
    {
        var screen = Open(SixBars);
        SelectNotesOfBars(screen, 1, 3);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new ArrangeIntoBarsCommand(screen.Selection.Items.ToList()));

        Assert.False(result.Success);
        Assert.Contains("is not selected", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Arrange_OverABarOfRestsThatIsNotSelected_Works()
    {
        var screen = Open(RestInTheMiddle);
        SelectNotesOfBars(screen, 1, 3);

        var result = screen.Apply(new ArrangeIntoBarsCommand(screen.Selection.Items.ToList()));

        Assert.True(result.Success, result.Message);
    }

    private static IEnumerable<Beat> Beats(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
}
