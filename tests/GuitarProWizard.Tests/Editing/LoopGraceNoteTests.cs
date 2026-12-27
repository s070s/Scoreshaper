using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A loop of selected notes lasts as long as they are written, also with grace notes at its ends (R14-Q22-002).</summary>
[Collection(AlphaTabCollection.Name)]
public class LoopGraceNoteTests
{
    private const double OneMillisecond = 1;
    private const double Bar = 2000;
    private const string Plain = ":4 1.6 2.6 3.6 4.6 ";
    private const string Graced = ":4 15.6{gr} 5.6 6.6 7.6 8.6 ";
    private const string TwiceGraced = ":4 15.6{gr} 14.6{gr} 5.6 6.6 7.6 8.6 ";

    private static EditorPlayback Prepared(string bars)
    {
        var playback = new EditorPlayback(TestSongs.FromAlphaTex("\\tempo 120 . " + bars + "|"));
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        return playback;
    }

    private static List<BeatPosition> Beats(int bar, int first, int count) =>
        Enumerable.Range(first, count).Select(beat => new BeatPosition(0, 0, bar, 0, beat)).ToList();

    private static double LoopLength(EditorPlayback playback, List<BeatPosition> beats)
    {
        var range = playback.RangeOf(beats, isLoop: true)!.Value;
        return range.End - range.Start;
    }

    [Theory]
    [InlineData(Graced)]
    [InlineData(TwiceGraced)]
    public void ABarBeforeGraceNotes_LoopsForTheLengthOfABar(string next)
    {
        var playback = Prepared(Plain + "| " + next);

        Assert.Equal(Bar, LoopLength(playback, Beats(0, 0, 4)), OneMillisecond);
    }

    [Theory]
    [InlineData(Plain)]
    [InlineData(Graced)]
    public void ABarThatStartsWithAGraceNote_LoopsForTheLengthOfABar(string next)
    {
        var playback = Prepared(Plain + "| " + Graced + "| " + next);

        Assert.Equal(Bar, LoopLength(playback, Beats(1, 0, 5)), OneMillisecond);
    }

    [Fact]
    public void ASelectionInsideABar_BeforeAGraceNote_EndsAtItsWrittenEnd()
    {
        var playback = Prepared(":4 1.6 2.6 15.6{gr} 3.6 4.6 ");

        Assert.Equal(Bar / 2, LoopLength(playback, Beats(0, 0, 2)), OneMillisecond);
    }

    [Fact]
    public void PlayedOnce_TheSelectionStillEndsBeforeTheNextGraceNote()
    {
        var playback = Prepared(Plain + "| " + Graced);

        var once = playback.RangeOf(Beats(0, 0, 4))!.Value;

        Assert.True(once.End < Bar - OneMillisecond, $"Ends at {once.End}.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("\\tf t8 ")]
    public void ALoopWithoutGraceNotes_KeepsItsTimes(string feel)
    {
        var playback = Prepared(feel + ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 | " + Plain);

        foreach (var beats in new[] { Beats(0, 0, 8), Beats(0, 1, 2) })
        {
            Assert.Equal(playback.RangeOf(beats), playback.RangeOf(beats, isLoop: true));
        }
    }

    [Fact]
    public void PlaySelectionWithLoop_GoesRoundTheWrittenLength()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\tempo 120 . " + Plain + "| " + Graced + "|"), "", SongPlace.New, [], []));
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        screen.Selection.SelectRange(beats[0], beats[3]);
        using var transport = new EditorTransport(screen) { Loops = true };

        var (start, problem) = transport.Begin(selectionOnly: true);

        Assert.True(start is not null, problem);
        var loop = start!.Loop!.Value;
        Assert.Equal(Bar, loop.End - loop.Start, OneMillisecond);
    }
}
