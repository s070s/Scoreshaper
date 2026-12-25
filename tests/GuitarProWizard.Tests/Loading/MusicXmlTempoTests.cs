using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The tempo and pedal marks of a MusicXML file, worked out from the file itself (alphaTab passes over dots, turns other note values upside down and misplaces marks).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlTempoTests
{
    private const int Divisions = 480;
    private const string WholeBar = "<note><pitch><step>C</step><octave>5</octave></pitch><duration>1920</duration><voice>1</voice><type>whole</type></note>";

    private static string Metronome(string unit, string perMinute, int dots = 0, string attributes = "") =>
        $"<direction-type><metronome{attributes}><beat-unit>{unit}</beat-unit>{string.Concat(Enumerable.Repeat("<beat-unit-dot/>", dots))}" +
        $"<per-minute>{perMinute}</per-minute></metronome></direction-type>";

    private static string Direction(string content) => $"<direction>{content}</direction>";

    private static string Sound(int tempo) => $"<sound tempo=\"{tempo}\"/>";

    /// <summary>Bars of 4/4; each text is what stands in the bar before its whole note.</summary>
    private static Score Song(params string[] bars)
    {
        const string attributes = "<attributes><divisions>480</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
        string measures = string.Concat(bars.Select((content, index) =>
            $"<measure number=\"{index + 1}\">{(index == 0 ? attributes : "")}{content}{WholeBar}</measure>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Flute</part-name></score-part></part-list><part id=\"P1\">{measures}</part></score-partwise>"));
    }

    private static List<(double Bpm, double Place, bool IsVisible)> Marks(Score score, int bar = 0) =>
        score.MasterBars[bar].TempoAutomations.Select(mark => (mark.Value, mark.RatioPosition, mark.IsVisible)).ToList();

    [Theory]
    [InlineData("quarter", "80", 1, 120, 120)]
    [InlineData("quarter", "80", 1, 0, 120)]
    [InlineData("quarter", "80", 2, 0, 140)]
    [InlineData("quarter", "80", 0, 0, 80)]
    [InlineData("quarter", "90", 0, 0, 90)]
    [InlineData("half", "100", 0, 0, 200)]
    [InlineData("half", "100", 0, 200, 200)]
    [InlineData("eighth", "120", 0, 0, 60)]
    [InlineData("whole", "60", 0, 0, 240)]
    [InlineData("half", "60", 1, 0, 180)]
    [InlineData("quarter", "c. 72", 0, 0, 72)]
    [InlineData("quarter", "72-80", 0, 0, 72)]
    public void AMetronomeMark_GivesOneTempo(string unit, string perMinute, int dots, int soundTempo, int expected)
    {
        string sound = soundTempo > 0 ? Sound(soundTempo) : "";

        var score = Song(Direction(Metronome(unit, perMinute, dots) + sound));

        Assert.Equal([(expected, 0.0, true)], Marks(score));
    }

    [Fact]
    public void ADottedQuarterTempo_IsTheTempoOfTheLaterBarsToo()
    {
        var score = Song(Direction(Metronome("quarter", "80", dots: 1) + Sound(120)), "", "");

        Assert.Equal(120, BarLayout.TempoBefore(score, 2));
        Assert.All(BarInfoReader.Read(score), bar => Assert.Equal(120, bar.Tempo));
    }

    [Fact]
    public void ASoundTempoStraightInABar_IsATempoAtItsPlace()
    {
        var score = Song("", Sound(84), "");

        // Shown, as it is the first tempo of the song and the file prints none.
        Assert.Equal([(84, 0.0, true)], Marks(score, 1));
        Assert.Equal(84, BarLayout.TempoBefore(score, 2));
    }

    [Fact]
    public void ASoundTempoAlone_IsShownOnlyWhenItIsTheFirstAndNothingIsPrinted()
    {
        Assert.Equal([(100, 0.0, true)], Marks(Song(Sound(100))));
        Assert.Equal([(100, 0.0, false)], Marks(Song(Sound(100), Direction(Metronome("quarter", "90")))));
    }

    [Theory]
    [InlineData("<offset sound=\"yes\">960</offset>", 0.5)]
    [InlineData("<offset>960</offset>", 0.0)]
    [InlineData("", 0.0)]
    public void TheOffsetOfADirection_MovesTheTempoOnlyWhenItCountsForTheSound(string offset, double place)
    {
        var score = Song(Direction(Metronome("quarter", "90") + offset));

        Assert.Contains(Marks(score), mark => mark.Bpm == 90 && mark.Place == place);
    }

    [Fact]
    public void ANegativeOffset_CountsBackFromThePlaceOfTheDirection()
    {
        string afterHalf = $"<forward><duration>{2 * Divisions}</duration></forward>{Direction(Metronome("quarter", "90") + $"<offset sound=\"yes\">-{Divisions}</offset>")}" +
            $"<backup><duration>{2 * Divisions}</duration></backup>";

        var score = Song("", afterHalf);

        Assert.Equal([(90, 0.25, true)], Marks(score, 1));
    }

    [Fact]
    public void ThePedalMarks_StandAtTheirOffsets()
    {
        var score = Song(Direction("<direction-type><pedal type=\"start\"/></direction-type><offset>960</offset>"));

        var pedal = score.Tracks[0].Staves[0].Bars[0].SustainPedals.Single();

        Assert.Equal(0.5, pedal.RatioPosition);
    }

    [Fact]
    public void AHiddenTempo_StaysHidden_AlsoAfterExportAndOpeningAgain()
    {
        var score = Song(Direction(Metronome("quarter", "90", attributes: " print-object=\"no\"") + Sound(90)));

        var again = ScoreReader.Load(MusicXmlWriter.Write(score).Bytes);

        Assert.Equal([(90, 0.0, false)], Marks(score));
        Assert.Equal([(90, 0.0, false)], Marks(again));
    }

    [Fact]
    public void TheTempoAtTheEndOfABar_IsTheLastOfTheMarksAtOnePlace()
    {
        var bar = new MasterBar();
        bar.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 120 });
        bar.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 80 });

        Assert.Equal(80, BarInfoReader.TempoAtEnd(bar));
    }
}
