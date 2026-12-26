using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollPlayLineTests
{
    private const int Quarter = 960;
    private const int Bar = Quarter * 4;
    private const int BarsInLongSong = 20;
    private const double BeatWidth = 60;
    private const double GridWidth = 960;
    private const string TwoBars = "\\tempo 120 . :4 1.6 2.6 3.6 4.6 | 5.6 5.6 5.6 5.6 |";
    private const string TempoChanges = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |";

    private static Score LongSong() =>
        TestSongs.FromAlphaTex("\\tempo 120 . " + string.Join(" | ", Enumerable.Repeat(":4 1.6 1.6 1.6 1.6", BarsInLongSong)) + " |");

    private static RollViewport ViewOf(RollTimeMap time, long scrollTick = 0)
    {
        var view = new RollViewport { Width = RollViewport.KeyColumnWidth + GridWidth, Height = 400, BeatWidth = BeatWidth };
        view.SetSong(time);
        view.ScrollTick = scrollTick;
        return view;
    }

    // ----- Lit notes (FR-C24) -----

    [Theory]
    [InlineData(0, 0)]
    [InlineData(Quarter - 1, 0)]
    [InlineData(Quarter, 1)]
    [InlineData((2 * Quarter) + 100, 2)]
    [InlineData(Bar + Quarter, 5)]
    public void LitNotes_AtATick_AreTheNotesSoundingThere(long tick, int expectedIndexInTrack)
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(TwoBars), 0, 0);

        var lit = RollPlayLine.LitNotes(model, tick);

        var note = Assert.Single(lit);
        Assert.Equal(model.NotesIn(0, long.MaxValue / 2, 0, 127).OrderBy(each => each.Start).ElementAt(expectedIndexInTrack), note);
    }

    [Fact]
    public void LitNotes_AfterTheLastNote_AreNone()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(TwoBars), 0, 0);

        Assert.Empty(RollPlayLine.LitNotes(model, 2 * Bar));
    }

    // ----- Whole-bar style (FR-M18) -----

    [Fact]
    public void BarBand_IsTheBarThatHoldsTheTick()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoBars));

        Assert.Equal(new RollTimeRange(0, Bar), RollPlayLine.BarBand(time, 100));
        Assert.Equal(new RollTimeRange(Bar, 2 * Bar), RollPlayLine.BarBand(time, Bar));
        Assert.Null(RollPlayLine.BarBand(RollTimeMap.From(new Score()), 0));
    }

    // ----- Ruler click to a beat (FR-M04) -----

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(Quarter + 400, 0, 1)]
    [InlineData(Bar + (3 * Quarter), 1, 3)]
    public void BeatAt_ATick_IsTheLastBeatThatStartsAtOrBeforeIt(long tick, int bar, int beat)
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        var position = RollPlayLine.BeatAt(score, RollTimeMap.From(score), 0, tick);

        Assert.Equal(new BeatPosition(0, 0, bar, 0, beat), position);
    }

    [Fact]
    public void BeatAt_ANoTrack_IsNull()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        Assert.Null(RollPlayLine.BeatAt(score, RollTimeMap.From(score), 5, 0));
    }

    // ----- Tempo shown above the roll (FR-M22) -----

    [Theory]
    [InlineData(0, "120 BPM")]
    [InlineData(1, "60 BPM")]
    [InlineData(2, "60 BPM")]
    public void TempoText_AtTheStartOfABar_IsTheLastTempoMarkAtOrBeforeIt(int bar, string expected)
    {
        var score = TestSongs.FromAlphaTex(TempoChanges);

        Assert.Equal(expected, RollPlayLine.TempoText(score, bar * 3840L));
    }

    // ----- Following by pages (FR-A23, BR-GA33) -----

    [Fact]
    public void FollowPlayLine_ALineInView_DoesNotMoveTheView()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()), Bar);

        bool moved = RollFollow.FollowPlayLine(view, Bar + (2 * Quarter));

        Assert.False(moved);
        Assert.Equal(Bar, view.ScrollTick);
    }

    [Fact]
    public void FollowPlayLine_ALinePastTheRightEdge_JumpsSoTheLineIsABeatFromTheLeft()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()));
        long visibleTo = view.VisibleTicks.To;

        bool moved = RollFollow.FollowPlayLine(view, visibleTo + (3 * Quarter));

        Assert.True(moved);
        Assert.Equal(visibleTo + (2 * Quarter), view.ScrollTick);
    }

    [Fact]
    public void FollowPlayLine_ALineInTheLastBeatOfTheView_JumpsBeforeItLeavesTheView()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()));
        long nearTheEdge = view.VisibleTicks.To - (Quarter / 2);

        Assert.True(RollFollow.FollowPlayLine(view, nearTheEdge));
        Assert.Equal(nearTheEdge - Quarter, view.ScrollTick);
    }

    [Fact]
    public void FollowPlayLine_ALoopGoingRound_BringsTheViewBackToTheLine()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()), 4 * Bar);

        bool moved = RollFollow.FollowPlayLine(view, 2 * Bar);

        Assert.True(moved);
        Assert.Equal((2 * Bar) - Quarter, view.ScrollTick);
    }

    [Fact]
    public void FollowPlayLine_AtTheStartOfTheSong_StaysAtTheStart()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()), 2 * Bar);

        RollFollow.FollowPlayLine(view, 0);

        Assert.Equal(0, view.ScrollTick);
    }

    // ----- The cursor moved by the Editor (Undo, the bar buttons, F8) -----

    [Fact]
    public void RevealCursor_ACursorOutOfView_BringsItIntoView()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()), 14 * Bar);

        bool moved = RollFollow.RevealCursor(view, Bar + Quarter, []);

        Assert.True(moved);
        Assert.InRange(Bar + Quarter, view.VisibleTicks.From, view.VisibleTicks.To - 1);
    }

    [Theory]
    [InlineData(Bar)]
    [InlineData(Bar + (2 * Quarter))]
    public void RevealCursor_ACursorInView_MovesNothing(int cursorTick)
    {
        var view = ViewOf(RollTimeMap.From(LongSong()), Bar);

        bool moved = RollFollow.RevealCursor(view, cursorTick, []);

        Assert.False(moved);
        Assert.Equal(Bar, view.ScrollTick);
    }

    [Fact]
    public void RevealCursor_AChangedNoteBelowTheRows_IsBroughtIntoView()
    {
        var view = ViewOf(RollTimeMap.From(LongSong()), Bar);
        int below = view.VisiblePitches.Low - 5;

        bool moved = RollFollow.RevealCursor(view, Bar + (2 * Quarter), [below]);

        Assert.True(moved);
        Assert.InRange(below, view.VisiblePitches.Low, view.VisiblePitches.High);
    }
}
