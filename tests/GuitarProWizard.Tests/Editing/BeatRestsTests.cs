using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB15-C05-C02: the rests a shorter note leaves show the beats of the bar.</summary>
[Collection(AlphaTabCollection.Name)]
public class BeatRestsTests
{
    private static Score Load(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static string Lengths(Score score, int bar = 0) => string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats
        .Where(beat => beat.GraceType == GraceType.None)
        .Select(beat => $"{(beat.Notes.Count == 0 ? "r" : "n")}{(int)beat.Duration}{new string('.', (int)beat.Dots)}"));

    private static EditResult Shorten(Score score, int beat, Duration length) =>
        new SetLengthCommand([new BeatPosition(0, 0, 0, 0, beat)], length).Apply(score);

    [Theory]
    [InlineData("0.6.1 |", 8, "n8 r8 r4 r2")]
    [InlineData("0.6.1 |", 4, "n4 r4 r2")]
    [InlineData("\\ts 3 4 0.6.2 r.4 |", 8, "n8 r8 r4 r4")]
    [InlineData("\\ts 6 8 0.6.2 0.6.4 |", 8, "n8 r4 r8 n4")]
    [InlineData("\\ac 0.6.2 0.6.8 |", 8, "n8 r4 r8 n8")]
    public void AShorterNote_LeavesRestsThatShowTheBeats(string bars, int length, string expected)
    {
        var score = Load(bars);

        var result = Shorten(score, 0, (Duration)length);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Lengths(score));
    }

    [Fact]
    public void AGraceNoteBeforeTheNote_ChangesNothing_AndOneUndoGivesTheOldSong()
    {
        var score = Load("3.6.8{gr} 0.6.1 |");
        var before = EditTestHelper.SavedContent(score);
        var command = new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 1)], Duration.Eighth);

        Assert.True(command.Apply(score).Success);
        Assert.Equal("n8 r8 r4 r2", Lengths(score));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARestAfterATriplet_KeepsTheFullLengthOfTheBar()
    {
        var score = Load("0.6.8{tu 3} 0.6.8{tu 3} 0.6.8{tu 3} 0.6.2{d} |");

        var result = Shorten(score, 3, Duration.Eighth);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3840, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Sum(beat => (int)beat.PlaybackDuration));
    }
}
