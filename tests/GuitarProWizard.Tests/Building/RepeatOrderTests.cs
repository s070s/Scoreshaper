using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Building;

/// <summary>"Write out repeats" writes the bars in the order the player plays them. Bars are counted from 1 here.</summary>
[Collection(AlphaTabCollection.Name)]
public class RepeatOrderTests
{
    private static Score Song(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static string Written(Score score) =>
        string.Join(" ", RepeatWriter.ExpandOrder(BarInfoReader.Read(score)).Select(index => index + 1));

    private static string Played(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    [Theory]
    // A repeat inside a repeat.
    [InlineData("\\ro :1 0.6 | \\ro \\rc 2 1.6 | \\rc 2 2.6 | 3.6 |", "1 2 2 3 1 2 2 3 4")]
    // Two repeat ends on one start.
    [InlineData("\\ro :1 0.6 | \\rc 2 1.6 | 2.6 | \\rc 2 3.6 | 4.6 |", "1 2 1 2 3 4 1 2 1 2 3 4 5")]
    // Only a first ending.
    [InlineData("\\ro :1 0.6 | \\ae 1 \\rc 2 1.6 | 2.6 | 3.6 |", "1 2 1 3 4")]
    [InlineData("\\ro :1 0.6 | \\ae 1 \\rc 3 1.6 | 2.6 |", "1 2 1 1 3")]
    // A two-bar and a three-bar first ending with every bar marked.
    [InlineData("\\ro :1 0.6 | \\ae 1 1.6 | \\ae 1 \\rc 2 2.6 | \\ae 2 3.6 | \\ae 2 4.6 | 5.6 |", "1 2 3 1 4 5 6")]
    [InlineData("\\ro :1 0.6 | \\ae 1 1.6 | \\ae 1 2.6 | \\ae 1 \\rc 2 3.6 | \\ae 2 4.6 | 5.6 |", "1 2 3 4 1 5 6")]
    // A last ending with three marked bars and bars after it.
    [InlineData("\\ro :1 0.6 | \\ae 1 \\rc 2 1.6 | \\ae 2 2.6 | \\ae 2 3.6 | \\ae 2 4.6 | 5.6 | 6.6 |", "1 2 1 3 4 5 6 7")]
    // An unmarked bar in the middle of the first ending.
    [InlineData("\\ro :1 0.6 | \\ae 1 1.6 | 2.6 | \\ae 1 \\rc 2 3.6 | \\ae 2 4.6 |", "1 2 3 4 1 5")]
    public void TheWrittenOutOrder_IsTheOrderThePlayerPlays(string bars, string expected)
    {
        var score = Song(bars);

        Assert.Equal(expected, Played(score));
        Assert.Equal(expected, Written(score));
    }

    [Fact]
    public void EndingsWithTheirOwnRepeatSigns_OverTwoBars_PlayInTurn()
    {
        // The player gets these endings wrong, so the order is pinned here and not compared with it.
        var score = Song("\\ro :1 0.6 | \\ae 1 1.6 | \\ae 1 \\rc 3 2.6 | \\ae 2 \\rc 3 3.6 | \\ae 3 4.6 | 5.6 |");

        Assert.Equal("1 2 3 1 4 1 5 6", Written(score));
    }

    [Fact]
    public void ATwoBarEnding_FromMusicXml_IsWrittenOutAsItIsPlayed()
    {
        var score = ScoreReader.Load(MusicXmlWithATwoBarEnding());

        Assert.Equal("1 2 3 1 4 5", Played(score));
        Assert.Equal("1 2 3 1 4 5", Written(score));
    }

    private static byte[] MusicXmlWithATwoBarEnding()
    {
        const string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";
        const string note = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note>";
        string[] bars =
        [
            attributes + "<barline location=\"left\"><repeat direction=\"forward\"/></barline>" + note,
            "<barline location=\"left\"><ending number=\"1\" type=\"start\"/></barline>" + note,
            note + "<barline location=\"right\"><ending number=\"1\" type=\"stop\"/><repeat direction=\"backward\"/></barline>",
            "<barline location=\"left\"><ending number=\"2\" type=\"start\"/></barline>" + note + "<barline location=\"right\"><ending number=\"2\" type=\"stop\"/></barline>",
            note,
        ];
        string measures = string.Concat(bars.Select((bar, index) => $"<measure number=\"{index + 1}\">{bar}</measure>"));
        return Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>" +
            $"<part id=\"P1\">{measures}</part></score-partwise>");
    }

    private static string Repeated(int bars, int times) =>
        "\\ro :1 0.6 | " + string.Concat(Enumerable.Repeat("1.6 | ", bars - 2)) + $"\\rc {times} 2.6 |";

    [Fact]
    public void ALoopOfOneBarRepeatedTwentyTimes_IsWrittenOutInFull()
    {
        var score = Song("\\ro \\rc 20 :1 0.6 |");

        Assert.Equal(string.Join(" ", Enumerable.Repeat("1", 20)), Written(score));
    }

    [Fact]
    public void FourBarsRepeatedTwentyFourTimes_GiveNinetySixBars()
    {
        var score = Song(Repeated(4, 24));

        Assert.Equal(96, RepeatWriter.ExpandOrder(BarInfoReader.Read(score)).Count);
    }

    [Fact]
    public void ASongLongerThanTheMostBars_IsRefused_NotCut()
    {
        var longest = BarInfoReader.Read(Song(Repeated(2, BarLayout.MostBars / 2)));
        var tooLong = BarInfoReader.Read(Song("\\ro \\rc 10001 :1 0.6 |"));

        Assert.Equal(BarLayout.MostBars, RepeatWriter.ExpandOrder(longest).Count);
        var error = Assert.Throws<InvalidDataException>(() => RepeatWriter.ExpandOrder(tooLong));
        Assert.Equal("With its repeats written out this song would be longer than 10,000 bars. Lower the repeat counts, or turn off Write out repeats, then try again.", error.Message);
    }
}
