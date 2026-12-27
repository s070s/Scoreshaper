using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>Double bar lines, volume, pan, swing and the C sign go into a MusicXML file and come back.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlBarMarkTests
{
    private const string Bar = "5.6 7.6 5.6 7.6";

    private static Score Song(int bars) => TestSongs.FromAlphaTex("\\title \"M\" . :4 " + string.Join(" | ", Enumerable.Repeat(Bar, bars)) + " |");

    private static Score ThroughMusicXml(Score score) => ScoreReader.Load(MusicXmlWriter.Write(score).Bytes);

    private static string Text(Score score) => Encoding.UTF8.GetString(MusicXmlWriter.Write(score).Bytes);

    private static XDocument Xml(Score score)
    {
        using var stream = new MemoryStream(MusicXmlWriter.Write(score).Bytes);
        return XDocument.Load(stream);
    }

    [Fact]
    public void SwingADoubleLineVolumeAndPan_ComeBack()
    {
        var score = Song(5);
        for (int bar = 1; bar <= 3; bar++)
        {
            score.MasterBars[bar].TripletFeel = TripletFeel.Triplet8th;
        }

        SetBarlineCommand.SetDouble(score.MasterBars[1], true);
        score.Tracks[0].PlaybackInfo.Volume = 8;
        score.Tracks[0].PlaybackInfo.Balance = 0;

        var read = ThroughMusicXml(score);

        Assert.Equal(score.MasterBars.Select(bar => bar.TripletFeel), read.MasterBars.Select(bar => bar.TripletFeel));
        Assert.Equal([false, true, false, false, false], read.MasterBars.Select(SetBarlineCommand.IsDouble));
        Assert.Equal(8, (int)read.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(0, (int)read.Tracks[0].PlaybackInfo.Balance);
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(read));
    }

    [Theory]
    [InlineData(TripletFeel.Triplet8th)]
    [InlineData(TripletFeel.Triplet16th)]
    [InlineData(TripletFeel.Dotted8th)]
    [InlineData(TripletFeel.Dotted16th)]
    [InlineData(TripletFeel.Scottish8th)]
    [InlineData(TripletFeel.Scottish16th)]
    public void EverySwingFeel_ComesBack(TripletFeel feel)
    {
        var score = Song(2);
        score.MasterBars[0].TripletFeel = feel;

        var read = ThroughMusicXml(score);

        Assert.Equal([feel, TripletFeel.NoTripletFeel], read.MasterBars.Select(bar => bar.TripletFeel));
    }

    [Fact]
    public void EveryVolumeAndPan_ComesBack()
    {
        var score = Song(1);
        for (int level = 0; level <= 16; level++)
        {
            score.Tracks[0].PlaybackInfo.Volume = level;
            score.Tracks[0].PlaybackInfo.Balance = level;

            var playback = ThroughMusicXml(score).Tracks[0].PlaybackInfo;

            Assert.Equal((level, level), ((int)playback.Volume, (int)playback.Balance));
        }
    }

    [Fact]
    public void APlainSong_AndADoubleLineAtTheEndOrAtARepeatEnd_WriteNoneOfTheseMarks()
    {
        var score = TestSongs.FromAlphaTex("\\title \"M\" . \\ro :4 " + Bar + " | \\rc 2 " + Bar + " | " + Bar + " |");
        SetBarlineCommand.SetDouble(score.MasterBars[1], true);
        SetBarlineCommand.SetDouble(score.MasterBars[2], true);

        string text = Text(score);

        Assert.DoesNotContain("light-light", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<swing>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("symbol=", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("4 4", "common")]
    [InlineData("2 2", "cut")]
    public void TheCSign_IsWrittenAndComesBack(string signature, string symbol)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"M\" . \\ts {signature} :2 5.6 7.6 |");
        score.MasterBars[0].TimeSignatureCommon = true;

        var time = Xml(score).Descendants("time").Single();
        var read = ThroughMusicXml(score);

        Assert.Equal(symbol, (string?)time.Attribute("symbol"));
        Assert.True(read.MasterBars[0].TimeSignatureCommon);
    }

    [Fact]
    public void AChangeOfOnlyTheSign_WritesTheTimeAgain()
    {
        var score = Song(2);
        score.MasterBars[0].TimeSignatureCommon = true;

        Assert.Equal(["common", null], Xml(score).Descendants("time").Select(time => (string?)time.Attribute("symbol")));
    }
}
