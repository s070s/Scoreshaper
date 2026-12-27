using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Who a MusicXML song is by, its title, and the hyphens of its words.</summary>
public class MusicXmlHeadAndLyricTests
{
    private static byte[] Song(string head, params string[] lyrics)
    {
        var notes = lyrics.Select(lyric => $"<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type>{lyric}</note>");
        return Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" + head +
            "<part-list><score-part id=\"P1\"><part-name>Voice</part-name></score-part></part-list><part id=\"P1\"><measure number=\"1\">" +
            "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" +
            string.Concat(notes) + "</measure></part></score-partwise>");
    }

    private static string Lyric(string syllabic, string text) => $"<lyric number=\"1\"><syllabic>{syllabic}</syllabic><text>{text}</text></lyric>";

    [Fact]
    public void TheComposerIsTheWriter_AndTheArrangerStandsInTheNotice()
    {
        const string head = "<identification><creator type=\"composer\">Ann Ames</creator><creator type=\"arranger\">Bo Berg</creator></identification>";

        var score = ScoreReader.Load(Song(head));

        Assert.Equal("Ann Ames", score.Music);
        Assert.Equal("Ann Ames", score.Artist);
        Assert.Contains("Arranged by Bo Berg", score.Notices);
    }

    [Fact]
    public void AnArrangerAlone_IsNoWriter_AndALyricistStays()
    {
        const string head = "<identification><creator type=\"arranger\">Bo Berg</creator><creator type=\"lyricist\">Cy Cole</creator></identification>";

        var score = ScoreReader.Load(Song(head));

        Assert.Equal("", score.Music);
        Assert.Equal("", score.Artist);
        Assert.Equal("Cy Cole", score.Words);
    }

    [Fact]
    public void ALargeTextInTheMiddleOfPageOne_IsTheTitleOfASongWithoutOne()
    {
        const string head = "<credit page=\"1\"><credit-words halign=\"center\" font-size=\"24\">Blue</credit-words><credit-words>Harbour</credit-words></credit>";

        Assert.Equal("Blue Harbour", ScoreReader.Load(Song(head)).Title.Replace('\u00A0', ' '));
    }

    [Fact]
    public void ASyllableThatGoesOn_HasItsHyphen_AndAWholeWordStaysWhole()
    {
        byte[] bytes = Song("", Lyric("begin", "Hal"), Lyric("middle", "le"), Lyric("end", "lu"), Lyric("single", "oh"));

        var staff = ScoreReader.Load(bytes).Tracks[0].Staves[0];
        var words = staff.Bars[0].Voices[0].Beats.Select(beat => LyricsText.LineOf(beat, 0));

        Assert.Equal(["Hal-", "le-", "lu", "oh"], words);
        Assert.Equal("Hal-le-lu oh", LyricsText.Read(staff, 0, 0));
    }
}
