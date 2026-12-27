using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A capo below 0 of an old Guitar Pro song is a lower tuning.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class CapoFixerTests
{
    private static readonly int[] EbStandard = [63, 58, 54, 49, 44, 39];
    private static readonly int[] DStandard = [62, 57, 53, 48, 43, 38];

    /// <summary>An Eb standard guitar with a capo of -1, as alphaTab reads it from the old file.</summary>
    private static Score SongWithCapoBelowZero()
    {
        var score = TestSongs.FromAlphaTex(":4 0.6 3.5 7.6{nh} 12.1 |");
        var staff = score.Tracks[0].Staves[0];
        staff.StringTuning = new Tuning("Eb standard", [.. EbStandard.Select(pitch => (double)pitch)], false);
        staff.Capo = -1;
        return score;
    }

    private static List<(double String, double Fret, double Pitch)> Notes(Score score) =>
        ScoreFacts.AllNotes(score).Select(note => (note.String, note.Fret, note.RealValue)).ToList();

    private static int[] TuningOf(Score score) => [.. score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch)];

    [Fact]
    public void ACapoBelowZero_BecomesALowerTuning_WithTheSameFretsAndSound()
    {
        var song = SongWithCapoBelowZero();
        var notes = Notes(song);

        var opened = TestSongs.RoundTrip(song);

        Assert.Equal(0, opened.Tracks[0].Staves[0].Capo);
        Assert.Equal(DStandard, TuningOf(opened));
        Assert.Equal("D standard", opened.Tracks[0].Staves[0].StringTuning.Name);
        Assert.Equal(notes, Notes(opened));
    }

    [Fact]
    public void AFixedSong_RetunedToDStandard_KeepsItsFrets()
    {
        var opened = TestSongs.RoundTrip(SongWithCapoBelowZero());
        var notes = Notes(opened);
        var tunings = new Dictionary<(int, int), NewTuning> { [(0, 0)] = new NewTuning([38, 43, 48, 53, 57, 62], "D standard") };

        Repitcher.Apply(opened, new PitchPlan { NewTunings = tunings });

        Assert.Equal(notes, Notes(opened));
    }

    [Fact]
    public void AFixedSong_KeepsItsPitchesThroughMusicXmlAndGuitarPro()
    {
        var song = SongWithCapoBelowZero();
        var pitches = Notes(song).Select(note => note.Pitch).ToList();
        var opened = TestSongs.RoundTrip(song);

        var fromMusicXml = ScoreReader.Load(MusicXmlWriter.Write(opened).Bytes);
        var again = TestSongs.RoundTrip(opened);

        Assert.Equal(pitches, Notes(fromMusicXml).Select(note => note.Pitch).ToList());
        Assert.Equal(Notes(opened), Notes(again));
        Assert.Equal(TuningOf(opened), TuningOf(again));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(12)]
    public void ACapoFromZeroUp_IsNotTouched(int capo)
    {
        var score = SongWithCapoBelowZero();
        score.Tracks[0].Staves[0].Capo = capo;

        CapoFixer.Fix(score);

        Assert.Equal(capo, score.Tracks[0].Staves[0].Capo);
        Assert.Equal(EbStandard, TuningOf(score));
    }

    [Fact]
    public void ADrumStaff_IsNotTouched()
    {
        var score = SongWithCapoBelowZero();
        score.Tracks[0].Staves[0].IsPercussion = true;

        CapoFixer.Fix(score);

        Assert.Equal(-1, score.Tracks[0].Staves[0].Capo);
        Assert.Equal(EbStandard, TuningOf(score));
    }

    [Fact]
    public void AStringThatWouldFallBelowZero_LeavesTheStaffAsItIs()
    {
        var score = SongWithCapoBelowZero();
        score.Tracks[0].Staves[0].StringTuning = new Tuning("Low", [63, 58, 54, 49, 44, 0], false);

        CapoFixer.Fix(score);

        Assert.Equal(-1, score.Tracks[0].Staves[0].Capo);
        Assert.Equal([63, 58, 54, 49, 44, 0], TuningOf(score));
    }
}
