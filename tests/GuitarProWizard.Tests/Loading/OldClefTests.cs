using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A low tuned guitar of an old Guitar Pro song gets the clef in which its notes need fewer extra lines.</summary>
[Collection(AlphaTabCollection.Name)]
public class OldClefTests
{
    // The highest string first; the seventh place is not used.
    private static readonly int[] LowGuitar = [60, 55, 51, 46, 41, 34, 0];
    private static readonly int[] LowestGuitar = [55, 50, 46, 41, 36, 29, 0];
    private static readonly int[] LowBass = [48, 43, 38, 33, 28, 23, 0];

    private static Staff Opened(byte[] bytes) => ScoreReader.Load(bytes).Tracks[0].Staves[0];

    private static byte[] Song(TestTrack track, params TestNote[] notes)
    {
        var builder = new OldSongBuilder { Tracks = [track] };
        TestBeat[] bar = [new TestBeat { Duration = -2, Notes = notes }];
        return builder.Build([bar], [[new TestBeat { Duration = -2 }]]);
    }

    private static TestTrack Guitar(int[] tuning) => new("Lead") { Tuning = tuning };

    private static void AssertClef(Clef expected, Staff staff) => Assert.All(staff.Bars, bar => Assert.Equal(expected, bar.Clef));

    [Fact]
    public void ALeadGuitar_GetsTheTrebleClef_AndKeepsItsTabAndOctave()
    {
        var staff = Opened(Song(Guitar(LowGuitar), new TestNote(6, 15)));

        AssertClef(Clef.G2, staff);
        var note = staff.Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((15, 6, 75), ((int)note.Fret, (int)note.String, (int)note.RealValue));
        Assert.Equal(-12, staff.DisplayTranspositionPitch);
        Assert.Equal(Ottavia.Regular, staff.Bars[0].ClefOttava);
    }

    [Fact]
    public void ARiffOnTheLowestString_KeepsTheBassClef() =>
        AssertClef(Clef.F4, Opened(Song(Guitar(LowestGuitar), new TestNote(1, 3))));

    [Fact]
    public void ABass_KeepsTheBassClef_HoweverHighItPlays() =>
        AssertClef(Clef.F4, Opened(Song(new TestTrack("Bass") { Tuning = LowBass, Instrument = 33 }, new TestNote(6, 20))));

    [Fact]
    public void AnEmptyLowGuitar_GetsTheTrebleClef() => AssertClef(Clef.G2, Opened(Song(Guitar(LowGuitar))));

    [Fact]
    public void AGuitarProSongInTheBassClef_StaysAsItIs()
    {
        var score = ScoreReader.Load(Song(Guitar(LowGuitar), new TestNote(6, 15)));
        foreach (var bar in score.Tracks[0].Staves[0].Bars)
        {
            bar.Clef = Clef.F4;
        }

        AssertClef(Clef.F4, Opened(GuitarProWriter.ToBytes(score)));
    }
}
