using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The music staff of a string part has five lines, not one for each string as MusicXML files say it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StaffLinesFixerTests
{
    private const string GuitarAndBass =
        "\\title \"L\" . \\track \"Guitar\" :4 0.6 2.6 3.6 0.6 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 |";

    private static List<(int Lines, int Strings)> Staves(Score score) =>
        [.. score.Tracks.Select(track => ((int)track.Staves[0].StandardNotationLineCount, track.Staves[0].Tuning.Count))];

    [Fact]
    public void AGuitarAndABassFromMusicXml_HaveFiveStaffLines_AndKeepTheirStrings()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndBass);

        var read = ScoreReader.Load(MusicXmlWriter.Write(score).Bytes);

        Assert.Equal([(5, 6), (5, 4)], Staves(read));
    }

    [Fact]
    public void AGuitarProSongSavedWithALinePerString_OpensWithFive()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndBass);
        score.Tracks[0].Staves[0].StandardNotationLineCount = 6;

        var read = ScoreReader.Load(TestSongs.ToGuitarProBytes(score));

        Assert.Equal((5, 6), Staves(read)[0]);
    }

    [Fact]
    public void ADrumStaffOfOneLine_KeepsIt()
    {
        var score = TestSongs.FromAlphaTex("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");
        score.Tracks[0].Staves[0].StandardNotationLineCount = 1;

        var read = ScoreReader.Load(TestSongs.ToGuitarProBytes(score));

        Assert.Equal(1, (int)read.Tracks[0].Staves[0].StandardNotationLineCount);
    }
}
