using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>SS-QB18-C13-C04: choosing another track inside the roll keeps the place on screen.</summary>
[Collection(AlphaTabCollection.Name)]
public class RollTrackSwitchTests
{
    private const int BarTicks = 3840;
    private const int GuitarE4 = 64;

    private static RollViewport View()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1");
        var view = new RollViewport { Width = 848, Height = RollViewport.RulerHeight + 300 };
        view.SetSong(RollTimeMap.From(score));
        return view;
    }

    [Fact]
    public void ChoosingTheRows_KeepsTheTimeAndTheZoom()
    {
        var view = View();
        view.ScrollTick = 5 * BarTicks;
        long tick = view.ScrollTick;
        double width = view.BeatWidth;

        view.CenterRow(GuitarE4 + 20);

        Assert.Equal(tick, view.ScrollTick);
        Assert.Equal(width, view.BeatWidth);
        double y = view.YOf(GuitarE4 + 20);
        Assert.InRange(y, RollViewport.RulerHeight, view.Height);
    }

    [Fact]
    public void TheClickedPitchWins_ElseThereIsNoRowWithoutNotes()
    {
        var view = View();

        Assert.Equal(GuitarE4, RollTrackSwitch.RowPitch(view, GuitarE4, [], []));
        Assert.Null(RollTrackSwitch.RowPitch(view, null, [], []));
    }

    [Fact]
    public void OnlyAnEmptySongNearItsStart_IsShownFromTheStart()
    {
        var empty = TestSongs.FromAlphaTex("\\title \"T\" . r.1 | r.1 | r.1 | r.1 | r.1 | r.1");
        var played = TestSongs.FromAlphaTex("\\title \"T\" . 0.6.1 | r.1 | r.1 | r.1 | r.1 | r.1");

        Assert.True(RollTrackSwitch.ShowsTheStartOfTheSong(empty, 0));
        Assert.False(RollTrackSwitch.ShowsTheStartOfTheSong(empty, 4));
        Assert.False(RollTrackSwitch.ShowsTheStartOfTheSong(played, 0));
    }

    [Fact]
    public void TheMiddleOfAnEmptyGuitarTrack_IsBetweenItsOpenStrings()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . r.1");

        // E2 (40) and E4 (64).
        Assert.Equal(52, RollTrackSwitch.EmptyTrackPitch(score.Tracks[0].Staves[0], View()));
    }

    [Fact]
    public void OnlyTheWaysInsideTheRoll_KeepTheView()
    {
        Assert.Contains("keptView = new RollKeptView(ModelTrack, IsDrumTrack, faintNote.Pitch);", AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"));
        Assert.Contains("keptView = new RollKeptView(ModelTrack, IsDrumTrack, null);", AppSource.File("ViewModels", "PianoRollViewModel.Tracks.cs"));
        Assert.Contains("needsCentering = keptView is null;", AppSource.File("ViewModels", "PianoRollViewModel.cs"));
        Assert.Contains("GoToTrack(track, scrollsRoll: false, scrollsScore: false)", AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs"));
    }
}
