using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A seventh string that the file left without a tuning and that no note uses gets one a fourth below its neighbour.</summary>
[Collection(AlphaTabCollection.Name)]
public class SilentStringTests
{
    private const string SevenStrings = "\\track \"G\" \\tuning E4 B3 G3 D3 A2 E2 B1 :4 ";

    private static Staff Opened(string notes, params double[] highToLow)
    {
        var score = TestSongs.FromAlphaTex(SevenStrings + notes);
        score.Tracks[0].Staves[0].StringTuning = new Tuning("", [.. highToLow], false);
        return ScoreReader.Load(GuitarProWriter.ToBytes(score)).Tracks[0].Staves[0];
    }

    private static List<(double String, double Fret)> Places(Staff staff) =>
        [.. staff.Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (note.String, note.Fret))];

    [Theory]
    [InlineData(64, 59, 55, 50, 45, 40, 35)]
    [InlineData(63, 58, 54, 49, 44, 39, 34)]
    public void AnUnusedStringAtZero_IsTunedAFourthBelowItsNeighbour(int first, int second, int third, int fourth, int fifth, int sixth, int expected)
    {
        var staff = Opened("3.1 5.6 r r |", first, second, third, fourth, fifth, sixth, 0);

        Assert.Equal(expected, staff.StringTuning.Tunings[6]);
        Assert.Equal([(7, 3), (2, 5)], Places(staff));
    }

    [Fact]
    public void TheNameIsStandardAgain() => Assert.Equal("Standard", Opened("3.1 r r r |", 64, 59, 55, 50, 45, 40, 0).StringTuning.Name);

    [Fact]
    public void AStringAtZeroWithANote_StaysAsItIs() => Assert.Equal(0, Opened("0.7 r r r |", 64, 59, 55, 50, 45, 40, 0).StringTuning.Tunings[6]);

    [Fact]
    public void ALowTunedStaff_StaysAsItIs()
    {
        var staff = Opened("3.1 r r r |", 36, 31, 26, 21, 16, 11, 0);

        Assert.Equal(0, staff.StringTuning.Tunings[6]);
    }

    [Fact]
    public void ARealSeventhString_IsUnchanged() =>
        Assert.Equal(35, Opened("3.1 r r r |", 64, 59, 55, 50, 45, 40, 35).StringTuning.Tunings[6]);

    [Fact]
    public void AnOldFile_GetsTheTrebleClefThatOnlyTheZeroTookAway()
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("Guitar") { Strings = 7 }] };
        byte[] bytes = builder.Build([[new TestBeat { Duration = -2, Notes = [new TestNote(6, 3)] }]]);

        var staff = ScoreReader.Load(bytes).Tracks[0].Staves[0];

        Assert.Equal(35, staff.StringTuning.Tunings[6]);
        Assert.All(staff.Bars, bar => Assert.Equal(Clef.G2, bar.Clef));
    }
}
