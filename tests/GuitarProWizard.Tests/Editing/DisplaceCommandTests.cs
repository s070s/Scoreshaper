using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class DisplaceCommandTests
{
    private const string Header = "\\title \"T\" . \\track \"A\" ";
    private const string OneBar = Header + ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 |";
    private const string TwoBars = Header + ":4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const int Eighth = 480;
    private const int Sixteenth = 240;
    private const int Quarter = 960;

    private static List<SelectedItem> Beats(int bar, int from, int to) =>
        [.. Enumerable.Range(from, to - from + 1).Select(beat => new SelectedItem(NoteCommandTests.Beat(bar, beat), null))];

    private static DisplaceCommand Displace(int shift, DisplaceEdge edge, int bar = 0, int from = 0, int to = 7) => new(Beats(bar, from, to), shift, edge);

    /// <summary>The bar's beats as the fret of the note ("r" for a rest) and the written length (8 = eighth).</summary>
    private static List<string> Bar(Score score, int bar) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => $"{(beat.Notes.Count == 0 ? "r" : (int)beat.Notes[0].Fret)}/{(int)beat.Duration}")];

    [Fact]
    public void Displace_LaterCutFillsTheOpenedStartWithARest_AndTheNoteThatPassesTheEndIsGone()
    {
        var score = TestSongs.FromAlphaTex(OneBar);

        var result = Displace(Eighth, DisplaceEdge.Cut).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["r/8", "1/8", "2/8", "3/8", "4/8", "5/8", "6/8", "7/8"], Bar(score, 0));
    }

    [Fact]
    public void Displace_EarlierCutFillsTheOpenedEndWithARest_AndTheFirstNoteIsGone()
    {
        var score = TestSongs.FromAlphaTex(OneBar);

        Assert.True(Displace(-Eighth, DisplaceEdge.Cut).Apply(score).Success);

        Assert.Equal(["2/8", "3/8", "4/8", "5/8", "6/8", "7/8", "8/8", "r/8"], Bar(score, 0));
    }

    [Fact]
    public void Displace_WrapBringsWhatPassesTheEndRoundToTheOtherSide_LaterAndEarlier()
    {
        var later = TestSongs.FromAlphaTex(OneBar);
        var earlier = TestSongs.FromAlphaTex(OneBar);

        Assert.True(Displace(Eighth, DisplaceEdge.Wrap).Apply(later).Success);
        Assert.True(Displace(-Eighth, DisplaceEdge.Wrap).Apply(earlier).Success);

        Assert.Equal(["8/8", "1/8", "2/8", "3/8", "4/8", "5/8", "6/8", "7/8"], Bar(later, 0));
        Assert.Equal(["2/8", "3/8", "4/8", "5/8", "6/8", "7/8", "8/8", "1/8"], Bar(earlier, 0));
    }

    [Fact]
    public void Displace_WrapSplitsANoteThatCrossesTheEdge_AndTheBarKeepsItsLength()
    {
        var score = TestSongs.FromAlphaTex(OneBar);

        var result = Displace(Sixteenth, DisplaceEdge.Wrap).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["8/16", "1/8", "2/8", "3/8", "4/8", "5/8", "6/8", "7/8", "8/16"], Bar(score, 0));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void Displace_ANoteCutAtABarLineIsTiedAcrossIt()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        var result = Displace(Eighth, DisplaceEdge.Cut, from: 0, to: 3).Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Equal(["r/8", "1/4", "2/4", "3/4", "4/8"], Bar(score, 0));

        var wholeSong = TestSongs.FromAlphaTex(TwoBars);
        var both = new DisplaceCommand([.. Beats(0, 0, 3), .. Beats(1, 0, 3)], Eighth, DisplaceEdge.Cut);
        Assert.True(both.Apply(wholeSong).Success);
        Assert.Equal(["r/8", "1/4", "2/4", "3/4", "4/8"], Bar(wholeSong, 0));
        Assert.Equal(["4/8", "5/4", "6/4", "7/4", "8/8"], Bar(wholeSong, 1));
        Assert.True(wholeSong.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);
        Assert.Equal(4, wholeSong.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].Fret);
    }

    [Fact]
    public void Displace_OnlyTheSelectedRangeMoves_TheMusicOutsideIsIdentical()
    {
        var score = TestSongs.FromAlphaTex(OneBar);

        Assert.True(Displace(Eighth, DisplaceEdge.Cut, from: 2, to: 5).Apply(score).Success);

        Assert.Equal(["1/8", "2/8", "r/8", "3/8", "4/8", "5/8", "7/8", "8/8"], Bar(score, 0));
    }

    [Fact]
    public void Displace_TheMovedNoteKeepsItsMidiValues_AlsoTheCopyOfASplitNote()
    {
        var score = TestSongs.FromAlphaTex(OneBar);
        var notes = ScoreFacts.AllNotes(score).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(Velocity: 100, OffsetTicks: 5));
        NotePerformances.Set(notes[7], new NotePerformance(Velocity: 40));

        Assert.True(Displace(Sixteenth, DisplaceEdge.Wrap).Apply(score).Success);

        var after = ScoreFacts.AllNotes(score).ToList();
        Assert.Equal([40, 100, 40], new[] { after[0], after[1], after[^1] }.Select(note => NotePerformances.Get(note)!.Velocity));
        Assert.Equal(5, NotePerformances.Get(after[1])!.OffsetTicks);
        Assert.Equal([8d, 1d, 8d], new[] { after[0], after[1], after[^1] }.Select(note => note.Fret));
    }

    [Fact]
    public void Displace_RefusesWhatCannotBeDoneRight_AndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(OneBar);
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal("Give a shift of one step or more, later or earlier.", Displace(0, DisplaceEdge.Cut).Apply(score).Message);
        Assert.Equal("The shift is as long as the selection or longer, so nothing would be left. Use a shorter shift, or wrap round.", Displace(8 * Eighth, DisplaceEdge.Cut).Apply(score).Message);
        Assert.Equal("The shift turns the selection all the way round, so nothing changes.", Displace(8 * Eighth, DisplaceEdge.Wrap).Apply(score).Message);
        Assert.Equal("Select notes or rests first.", new DisplaceCommand([], Eighth, DisplaceEdge.Cut).Apply(score).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));

        var tuplets = TestSongs.FromAlphaTex(Header + ":8 1.6 {tu 3} 2.6 3.6 4.6 5.6 r r r |");
        Assert.Equal("A tuplet in bar 1 of A is incomplete, so nothing was changed: complete it or make its notes plain first.", Displace(Eighth, DisplaceEdge.Cut, to: 4).Apply(tuplets).Message);
    }

    [Fact]
    public void Displace_UndoRestoresTheFileExactly_ForWrapWithASplitAndForCut()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(OneBar), Displace(Sixteenth, DisplaceEdge.Wrap));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), new DisplaceCommand([.. Beats(0, 0, 3), .. Beats(1, 0, 3)], Eighth, DisplaceEdge.Cut));
    }

    [Theory]
    [InlineData("ss", DisplaceEdge.Cut, "5.6 r r r", Eighth)]
    [InlineData("h", DisplaceEdge.Cut, "5.6 r r r", Eighth)]
    [InlineData("ss", DisplaceEdge.Wrap, "5.6 6.6 7.6 9.6", Quarter)]
    public void Displace_TakesOffAMarkFromTheBarBeforeThatLostItsSecondNote(string mark, DisplaceEdge edge, string second, int shift)
    {
        var score = TestSongs.FromAlphaTex(Header + $":4 1.6 1.6 3.6{{{mark}}} r | {second} |");
        var before = EditTestHelper.SavedContent(score);
        var command = Displace(shift, edge, bar: 1, from: 0, to: 3);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Dropped 1 slide or hammer-on that lost its next note.", result.Message, StringComparison.Ordinal);
        var leading = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes[0];
        Assert.False(leading.IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, leading.SlideOutType);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private const string LostOne = "Dropped 1 slide or hammer-on that lost its next note.";

    // Reading a text does not link a slide over a whole bar of rests, so the test links it as the Editor does after a change.
    private static void SlideTo(Note origin, Note target)
    {
        origin.SlideOutType = SlideOutType.Legato;
        origin.SlideTarget = target;
        target.SlideOrigin = origin;
    }

    [Fact]
    public void Displace_ALegatoSlideThatLedOverABarOfRests_IsLost_AndItsTargetIsStruck()
    {
        using var folder = new TempFolder("lostslide");
        var score = TestSongs.FromAlphaTex(Header + ":4 5.6 1.6 r r | r.1 | :4 3.6 r r r |");
        var origin = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        var target = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0];
        SlideTo(origin, target);
        var before = EditTestHelper.SavedContent(score);
        var command = Displace(3 * Quarter, DisplaceEdge.Wrap, 0, 0, 3);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains(LostOne, result.Message, StringComparison.Ordinal);
        Assert.Equal(SlideOutType.None, origin.SlideOutType);
        Assert.Null(target.SlideOrigin);
        string midi = Path.Combine(folder.Path, "song.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, midi, out _));
        var struck = Melanchall.DryWetMidi.Core.MidiFile.Read(midi).Chunks.OfType<Melanchall.DryWetMidi.Core.TrackChunk>().SelectMany(chunk => chunk.Events).OfType<Melanchall.DryWetMidi.Core.NoteOnEvent>()
            .Where(noteOn => (int)noteOn.NoteNumber == (int)target.RealValue);
        Assert.Single(struck);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Displace_ASlideFromBarsBeforeTheRange_GoesWithItsNextNote_AndUndoGivesItBack()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 r r r 1.6 | r.1 | :4 3.6 5.6 r r |");
        var bars = score.Tracks[0].Staves[0].Bars;
        SlideTo(bars[0].Voices[0].Beats[3].Notes[0], bars[2].Voices[0].Beats[0].Notes[0]);
        var before = EditTestHelper.SavedContent(score);
        var command = Displace(3 * Quarter, DisplaceEdge.Wrap, 2, 0, 3);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains(LostOne, result.Message, StringComparison.Ordinal);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
