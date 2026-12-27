using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The verses of a MusicXML song stand in the order of their numbers, and every bar has the clef and key the file names for it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlVerseClefKeyTests
{
    private static byte[] Song(params string[] parts)
    {
        string list = string.Concat(parts.Select((_, index) => $"<score-part id=\"P{index + 1}\"><part-name>Part {index + 1}</part-name></score-part>"));
        string bodies = string.Concat(parts.Select((measures, index) => $"<part id=\"P{index + 1}\">{measures}</part>"));
        return Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>{list}</part-list>{bodies}</score-partwise>");
    }

    private static string Measures(params string[] contents) => string.Concat(contents.Select((content, index) =>
        $"<measure number=\"{index + 1}\">{(index == 0 ? "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" : "")}{content}</measure>"));

    private static string Note(string words = "", int staff = 1, int duration = 1, string type = "quarter") =>
        $"<note><pitch><step>C</step><octave>4</octave></pitch><duration>{duration}</duration><voice>{staff}</voice><type>{type}</type><staff>{staff}</staff>{words}</note>";

    private static string Word(string number, string text) => $"<lyric number=\"{number}\"><syllabic>single</syllabic><text>{text}</text></lyric>";

    private static List<List<string>> Words(Score score, int track) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats
        .Where(beat => beat.Lyrics is not null).Select(beat => beat.Lyrics!.ToList()).ToList();

    [Fact]
    public void VerseTwoThatBeginsFirst_StandsBehindVerseOne_InItsPartOnly()
    {
        string secondFirst = Measures(Note(Word("2", "pick")) + Note(Word("1", "one") + Word("2", "two")) + Note() + Note());
        string inOrder = Measures(Note(Word("1", "one") + Word("2", "two") + Word("3", "three")) + Note() + Note() + Note());

        var score = ScoreReader.Load(Song(secondFirst, inOrder));

        Assert.Equal([["", "pick"], ["one", "two"]], Words(score, 0));
        Assert.Equal([["one", "two", "three"]], Words(score, 1));
    }

    [Fact]
    public void AGapInTheNumbers_StaysClosed()
    {
        string measures = Measures(Note(Word("3", "c")) + Note(Word("1", "a")) + Note() + Note());

        var score = ScoreReader.Load(Song(measures));

        Assert.Equal([["", "c"], ["a", ""]], Words(score, 0));
    }

    private static string ClefOf(string sign, int line, int? octave = null, int number = 1) =>
        $"<clef number=\"{number}\"><sign>{sign}</sign><line>{line}</line>{(octave is null ? "" : $"<clef-octave-change>{octave}</clef-octave-change>")}</clef>";

    private static string Attributes(string content) => $"<attributes>{content}</attributes>";

    private static string Whole(int staff = 1) => Note(staff: staff, duration: 4, type: "whole");

    private static List<Bar> Bars(Score score, int staff) => score.Tracks[0].Staves[staff].Bars.ToList();

    [Theory]
    [InlineData(2, Ottavia._15ma)]
    [InlineData(-2, Ottavia._15mb)]
    [InlineData(1, Ottavia._8va)]
    [InlineData(-1, Ottavia._8vb)]
    public void AClefWithAnOctaveMark_HoldsItFromThatBarOn(int change, Ottavia expected)
    {
        string measures = Measures(Attributes(ClefOf("G", 2, change)) + Whole(), Whole());

        var score = ScoreReader.Load(Song(measures));

        Assert.All(Bars(score, 0), bar => Assert.Equal(expected, bar.ClefOttava));
    }

    [Theory]
    [InlineData("F", 4, Clef.F4)]
    [InlineData("G", 2, Clef.G2)]
    public void AClefWithoutAnOctaveMark_HasNone(string sign, int line, Clef expected)
    {
        string measures = Measures(Attributes(ClefOf("G", 2, -1)) + Whole(), Attributes(ClefOf(sign, line)) + Whole(), Whole());

        var score = ScoreReader.Load(Song(measures));

        Assert.All(Bars(score, 0).Skip(1), bar => Assert.Equal((expected, Ottavia.Regular), (bar.Clef, bar.ClefOttava)));
    }

    private static string TwoStaves() => Attributes("<staves>2</staves>" + ClefOf("G", 2) + ClefOf("F", 4, number: 2));

    private static string Key(int fifths) => Attributes($"<key><fifths>{fifths}</fifths></key>");

    private static string Both() => Whole() + "<backup><duration>4</duration></backup>" + Whole(staff: 2);

    private static List<int> Keys(Score score, int staff) => Bars(score, staff).Select(bar => (int)bar.KeySignature).ToList();

    [Fact]
    public void AKeyChangeInABarWithoutNotesForTheSecondStaff_HoldsForBothStaves()
    {
        string measures = Measures(TwoStaves() + Both(), Key(2) + Whole(), Both());

        var score = ScoreReader.Load(Song(measures));

        Assert.Equal([0, 2, 2], Keys(score, 0));
        Assert.Equal([0, 2, 2], Keys(score, 1));
    }

    [Fact]
    public void AStaffWithoutNotesBeforeTheChange_KeepsTheOldKeyThere()
    {
        string measures = Measures(TwoStaves() + Whole(), Whole(), Whole(), Whole(), Key(3) + Both());

        var score = ScoreReader.Load(Song(measures));

        Assert.Equal([0, 0, 0, 0, 3], Keys(score, 1));
    }

    [Fact]
    public void AKeyBehindTheFirstNote_CountsFromTheNextBar()
    {
        string half = Note(duration: 2, type: "half");
        string measures = Measures(Whole(), half + Key(4) + half, Whole());

        var score = ScoreReader.Load(Song(measures));

        Assert.Equal([0, 0, 4], Keys(score, 0));
    }

    [Fact]
    public void AClarinetWithAKeyInsideABar_ShowsItFromTheNextBar()
    {
        string half = Note(duration: 2, type: "half");
        string first = Attributes("<key><fifths>2</fifths></key><transpose><chromatic>-2</chromatic></transpose>") + Whole();
        string measures = Measures(first, half + Key(4) + half, Whole());

        var score = ScoreReader.Load(Song(measures));

        Assert.Equal([2, 2, 4], Bars(score, 0).Select(bar => (int)WrittenKeySignature.Shown(bar)));
    }
}
