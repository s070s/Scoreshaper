using System.Text;
using GuitarProWizard.Core.Loading;
using AlphaTab.Model;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A move of the whammy bar in a MusicXML song is no bend of the string.</summary>
public class MusicXmlWhammyTests
{
    private static Beat FirstBeat(string bends)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list><part id=\"P1\"><measure number=\"1\">" +
            "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>TAB</sign><line>5</line></clef>" +
            "<staff-details><staff-lines>6</staff-lines></staff-details></attributes>" +
            "<note><pitch><step>E</step><octave>2</octave></pitch><duration>4</duration><type>whole</type><notations><technical><string>6</string><fret>0</fret>" +
            bends + "</technical></notations></note></measure></part></score-partwise>");
        return ScoreReader.Load(bytes).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
    }

    private static string Bend(int alter, string marks = "") => $"<bend><bend-alter>{alter}</bend-alter>{marks}</bend>";

    [Fact]
    public void ADiveWithTheBar_GoesDown()
    {
        var beat = FirstBeat(Bend(-2, "<with-bar/>"));

        Assert.False(beat.Notes[0].HasBend);
        Assert.True(beat.HasWhammyBar);
        Assert.Equal(-4, beat.WhammyBarPoints!.Last().Value);
    }

    [Fact]
    public void ADipAndBack_EndsAtRest()
    {
        var beat = FirstBeat(Bend(-2, "<with-bar/>") + Bend(0, "<release/><with-bar/>"));

        Assert.Equal(-4, beat.WhammyBarPoints!.Min(point => point.Value));
        Assert.Equal(0, beat.WhammyBarPoints!.Last().Value);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    [InlineData(0)]
    public void AReleaseOfAStringBend_ComesDown(int release)
    {
        var note = FirstBeat(Bend(2) + Bend(release, "<release/>")).Notes[0];

        Assert.True(note.HasBend);
        Assert.False(note.Beat.HasWhammyBar);
        Assert.Equal(4, note.BendPoints!.Max(point => point.Value));
        Assert.Equal(0, note.BendPoints!.OrderBy(point => point.Offset).Last().Value);
    }

    [Fact]
    public void ABentNoteWithAMoveOfTheBar_KeepsItsBend()
    {
        var note = FirstBeat(Bend(2) + Bend(-2, "<with-bar/>")).Notes[0];

        Assert.True(note.HasBend);
        Assert.False(note.Beat.HasWhammyBar);
        Assert.Equal(4, note.BendPoints!.Last().Value);
    }
}
