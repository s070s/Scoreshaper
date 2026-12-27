using System.Text;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The endings of a MusicXML song count when any of its parts names them.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlEndingFixerTests
{
    private const string Note = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note>";
    private const string RepeatStart = "<barline location=\"left\"><repeat direction=\"forward\"/></barline>";
    private const string RepeatEnd = "<repeat direction=\"backward\"/>";

    private static string Ending(int number, string type) => $"<ending number=\"{(number == 1 ? "1" : "2")}\" type=\"{type}\"/>";

    /// <summary>Four bars: the repeat starts at bar 1, the first ending is bars 2 and 3, the second is bar 4.</summary>
    private static string Part(string id, bool hasEndings)
    {
        string firstStart = hasEndings ? $"<barline location=\"left\">{Ending(1, "start")}</barline>" : "";
        string firstStop = $"<barline location=\"right\">{(hasEndings ? Ending(1, "stop") : "")}{RepeatEnd}</barline>";
        string secondStart = hasEndings ? $"<barline location=\"left\">{Ending(2, "start")}</barline>" : "";
        string secondStop = hasEndings ? $"<barline location=\"right\">{Ending(2, "discontinue")}</barline>" : "";
        return $"<part id=\"{id}\">" +
            $"<measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>{RepeatStart}{Note}</measure>" +
            $"<measure number=\"2\">{firstStart}{Note}</measure>" +
            $"<measure number=\"3\">{Note}{firstStop}</measure>" +
            $"<measure number=\"4\">{secondStart}{Note}{secondStop}</measure></part>";
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void EndingsNamedByAnyPart_GiveTheSameEndingsAndPlayOrder(bool inFirst, bool inSecond)
    {
        string xml = "<?xml version=\"1.0\"?><score-partwise version=\"4.0\"><part-list>" +
            "<score-part id=\"P1\"><part-name>A</part-name></score-part><score-part id=\"P2\"><part-name>B</part-name></score-part></part-list>" +
            $"{Part("P1", inFirst)}{Part("P2", inSecond)}</score-partwise>";

        var score = ScoreReader.Load(Encoding.UTF8.GetBytes(xml));

        Assert.Equal([0, 1, 1, 2], score.MasterBars.Select(bar => (int)bar.AlternateEndings));
        Assert.Equal([0, 1, 2, 0, 3], new RepeatPlayOrder(BarInfoReader.Read(score)).Read(100));
    }

    /// <summary>The Ending window and the export stop at 8, so a higher number would give an ending that nothing can change.</summary>
    [Theory]
    [InlineData("9", 0)]
    [InlineData("1, 9", 1)]
    public void AnEndingNumberAboveEight_GivesNoEnding(string number, int expected)
    {
        string xml = "<?xml version=\"1.0\"?><score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>A</part-name></score-part></part-list>" +
            "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" +
            $"<barline location=\"left\"><ending number=\"{number}\" type=\"start\"/></barline>{Note}" +
            $"<barline location=\"right\"><ending number=\"{number}\" type=\"stop\"/>{RepeatEnd}</barline></measure></part></score-partwise>";

        var score = ScoreReader.Load(Encoding.UTF8.GetBytes(xml));

        Assert.Equal(expected, (int)score.MasterBars[0].AlternateEndings);
    }
}
