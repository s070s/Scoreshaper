using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A MusicXML file names the places where another program began its lines; this app's page is laid out like that of every other song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlLineBreakTests
{
    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";

    private const string Note = "<note><pitch><step>C</step><octave>5</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note>";

    private const double PageWidth = 1100;

    /// <summary>Twelve bars of one part, with a new line of the other program before bars 5 and 9.</summary>
    private static Score Load()
    {
        string bars = string.Concat(Enumerable.Range(1, 12).Select(number =>
            $"<measure number=\"{number}\">{(number == 1 ? Attributes : "")}{(number is 5 or 9 ? "<print new-system=\"yes\"/>" : "")}{Note}</measure>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
            + $"<part-list><score-part id=\"P1\"><part-name>Flute</part-name></score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>"));
    }

    [Fact]
    public void AnOpenedSong_HasNoLineBreaksOfTheOtherProgram()
    {
        var score = Load();

        Assert.All(score.Tracks, track => Assert.Null(track.LineBreaks));
    }

    [Fact]
    public void WithThreeBarsPerLine_EveryLineOfThePageHasThreeBars()
    {
        var score = Load();
        Assert.True(new BarsPerLineCommand(3).Apply(score).Success || BarsPerLineChoice.Of(score) == 3);

        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        List<int> sizes = [.. page.DrawWindow(0).Select(line => line.LastBar - line.FirstBar + 1)];

        Assert.Equal([3, 3, 3, 3], sizes);
    }
}
