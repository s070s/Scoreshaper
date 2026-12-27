using AlphaTab.Model;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>Tidying a sheet goes by written lengths, and new rests stay under the lines of the rest they come from.</summary>
[Collection(AlphaTabCollection.Name)]
public class SheetWrittenLengthTests
{
    private static List<Beat> BeatsOfFirstBar(Score score) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats];

    [Theory]
    [InlineData(":8 3.3{gr} :1 5.3 |")]
    [InlineData(":8 3.3{gr} 4.3{gr} :1 5.3 |")]
    public void ABarBeforeGraceNotes_IsTidied(string nextBar)
    {
        string song = "\\title \"T\" . :16 r r 0.6 0.6 :4 0.6 0.6 :8 0.6 :16 0.6 r | " + nextBar;
        var original = TestSongs.FromAlphaTex(song);
        var copy = TestSongs.FromAlphaTex(song);

        SheetCleaner.Clean(copy, new SheetSettings { CloseGaps = SheetGapLimit.Sixteenth });

        var beats = BeatsOfFirstBar(copy);
        Assert.Equal(Duration.Eighth, beats[0].Duration);
        Assert.Equal(Duration.Eighth, beats[^1].Duration);
        Assert.False(beats[^1].IsRest);
        Assert.Equal("", SheetVerifier.Compare(original, copy, SheetGapLimit.Sixteenth));
    }

    [Fact]
    public void ABarWithSevenEighths_IsTidied_AndKeepsItsGroup()
    {
        string group = string.Concat(Enumerable.Repeat("0.6{tu 7} ", 7));
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :8 " + group + ":16 r r :8 0.6 :4 0.6 |");

        SheetCleaner.Clean(score, new SheetSettings());

        var beats = BeatsOfFirstBar(score);
        Assert.Equal(7, beats.Count(beat => beat.HasTuplet));
        Assert.True(beats[7].IsRest);
        Assert.Equal(Duration.Eighth, beats[7].Duration);
    }

    [Theory]
    [InlineData(CrescendoType.None)]
    [InlineData(CrescendoType.Crescendo)]
    public void ARestWrittenAsTwo_StaysUnderTheOctaveLineAndTheHairpin(CrescendoType hairpin)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :16 0.6 :8 r{d} :4 0.6 0.6 0.6 |");
        foreach (var beat in BeatsOfFirstBar(score))
        {
            beat.Ottava = Ottavia._8va;
        }

        BeatsOfFirstBar(score)[1].Crescendo = hairpin;

        SheetCleaner.Clean(score, new SheetSettings());

        var beats = BeatsOfFirstBar(score);
        Assert.Equal(6, beats.Count);
        Assert.All(beats, beat => Assert.Equal(Ottavia._8va, beat.Ottava));
        Assert.Equal(hairpin, beats[2].Crescendo);
    }

    [Fact]
    public void AHairpinOnARestBeforeAPlainRest_GetsNoLonger()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :16 0.6 r r r :4 0.6 0.6 0.6 |");
        BeatsOfFirstBar(score)[1].Crescendo = CrescendoType.Crescendo;

        SheetCleaner.Clean(score, new SheetSettings());

        var beats = BeatsOfFirstBar(score);
        Assert.Equal(CrescendoType.Crescendo, beats[1].Crescendo);
        Assert.Equal(CrescendoType.None, beats[2].Crescendo);
    }
}
