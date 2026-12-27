using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The second note of a trill of a MusicXML song is counted from the pitch of its note, and a wavy line without a trill is a vibrato.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlTrillTests
{
    private static byte[] Song(string attributes, params string[] measures)
    {
        string first = $"<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>{attributes}</attributes>";
        string bars = string.Concat(measures.Select((measure, index) => $"<measure number=\"{index + 1}\">{(index == 0 ? first : "")}{measure}</measure>"));
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>");
    }

    private static string TabStaff()
    {
        (string Step, int Octave)[] strings = [("E", 2), ("A", 2), ("D", 3), ("G", 3), ("B", 3), ("E", 4)];
        string tunings = string.Concat(strings.Select((tuning, index) =>
            $"<staff-tuning line=\"{index + 1}\"><tuning-step>{tuning.Step}</tuning-step><tuning-octave>{tuning.Octave}</tuning-octave></staff-tuning>"));
        return $"<clef><sign>TAB</sign><line>5</line></clef><staff-details><staff-lines>6</staff-lines>{tunings}</staff-details>";
    }

    private static string Written(string step, int octave, string ornaments = "", int alter = 0, string technical = "", bool ornamentsFirst = false,
        string tie = "", int staff = 1)
    {
        string marks = ornaments.Length == 0 ? "" : $"<ornaments>{ornaments}</ornaments>";
        string tab = technical.Length == 0 ? "" : $"<technical>{technical}</technical>";
        string tied = tie.Length == 0 ? "" : $"<tied type=\"{tie}\"/>";
        string notations = ornamentsFirst ? marks + tab : tab + marks;
        return $"<note><pitch><step>{step}</step><alter>{alter}</alter><octave>{octave}</octave></pitch><duration>1</duration><voice>{staff}</voice><type>quarter</type>" +
            $"<staff>{staff}</staff><notations>{tied}{notations}</notations></note>";
    }

    private static string Trill(string step = "", string accidental = "") =>
        (step.Length == 0 ? "<trill-mark/>" : $"<trill-mark trill-step=\"{step}\"/>") + (accidental.Length == 0 ? "" : $"<accidental-mark>{accidental}</accidental-mark>");

    private static string Line(string type) => $"<wavy-line type=\"{type}\" number=\"1\"/>";

    private static string Four(string first) => first + Written("C", 4) + Written("C", 4) + Written("C", 4);

    private static List<Note> Notes(Score score, int staff = 0) => TrackSongs.Notes(score.Tracks[0]).Where(note => note.Beat.Voice.Bar.Staff.Index == staff).ToList();

    private static List<int> Trills(Score score) => Notes(score).Select(note => (int)note.TrillValue).ToList();

    [Theory]
    [InlineData("", false, 69)]
    [InlineData("", true, 69)]
    [InlineData("half", false, 68)]
    [InlineData("whole", true, 69)]
    [InlineData("unison", false, -1)]
    public void ATrillOnAString_IsCountedFromTheNote(string step, bool trillFirst, int expected)
    {
        string note = Written("G", 4, Trill(step), technical: "<string>2</string><fret>8</fret>", ornamentsFirst: trillFirst);

        var score = ScoreReader.Load(Song(TabStaff(), Four(note)));

        Assert.Equal(expected, (int)Notes(score)[0].TrillValue);
    }

    [Theory]
    [InlineData(0, "E", 0, "", 1)]
    [InlineData(0, "B", 0, "", 1)]
    [InlineData(0, "D", 0, "", 2)]
    [InlineData(1, "F", 1, "", 1)]
    [InlineData(-1, "A", 0, "natural", 2)]
    public void ATrillWithoutAStep_GoesToTheNextNoteOfTheKeyOrOfItsSign(int fifths, string step, int alter, string accidental, int expected)
    {
        var score = ScoreReader.Load(Song($"<key><fifths>{fifths}</fifths></key>", Four(Written(step, 4, Trill(accidental: accidental), alter))));

        var note = Notes(score)[0];
        Assert.Equal((int)note.RealValue + expected, (int)note.TrillValue);
    }

    [Theory]
    [InlineData("E", 74, 75)]
    [InlineData("D", 72, 74)]
    public void ABFlatClarinet_TrillsBetweenSoundingNotesOfItsWrittenKey(string step, int sounding, int second)
    {
        var score = ScoreReader.Load(Song("<transpose><chromatic>-2</chromatic></transpose>", Four(Written(step, 5, Trill()))));

        var note = Notes(score)[0];
        Assert.Equal((sounding, second), ((int)note.RealValue, (int)note.TrillValue));
    }

    [Fact]
    public void AFluteWithoutStrings_TrillsAWholeTone()
    {
        var score = ScoreReader.Load(Song("", Four(Written("C", 5, Trill("whole")))));

        Assert.Equal(74, (int)Notes(score)[0].TrillValue);
    }

    [Fact]
    public void ALineOverABarLine_TakesTheTrillToEveryNote_AndOnlyToThose()
    {
        string first = Written("C", 4) + Written("C", 4) + Written("C", 4, Trill("whole") + Line("start")) + Written("C", 4, tie: "start");
        string second = Written("C", 4, tie: "stop") + Written("C", 4, Line("stop")) + Written("C", 4) + Written("C", 4);

        var score = ScoreReader.Load(Song("", first, second));

        Assert.Equal([-1, -1, 62, 62, 62, 62, -1, -1], Trills(score));
        Assert.All(Notes(score), note => Assert.Equal(VibratoType.None, note.Vibrato));
    }

    [Fact]
    public void ALineWithoutATrill_IsAVibrato_AlsoBehindATrillLine_AndOnOneNote()
    {
        string first = Written("C", 4, Trill("half") + Line("start")) + Written("C", 4, Line("stop")) +
            Written("C", 4, Line("start")) + Written("C", 4, Line("stop"));
        string second = Written("C", 4, Line("start") + Line("stop")) + Written("C", 4) + Written("C", 4) + Written("C", 4);

        var score = ScoreReader.Load(Song("", first, second));

        Assert.Equal([61, 61, -1, -1, -1, -1, -1, -1], Trills(score));
        Assert.Equal([false, false, true, true, true, false, false, false], Notes(score).Select(note => note.Vibrato == VibratoType.Slight).ToList());
    }

    [Fact]
    public void EachStaffHasItsOwnLine()
    {
        string attributes = "<staves>2</staves><clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef>";
        string upper = Written("C", 4, Trill("whole") + Line("start")) + Written("C", 4, Line("stop")) + Written("C", 4) + Written("C", 4);
        string lower = Written("C", 3, Line("start"), staff: 2) + Written("C", 3, Line("stop"), staff: 2) + Written("C", 3, staff: 2) + Written("C", 3, staff: 2);

        var score = ScoreReader.Load(Song(attributes, upper + "<backup><duration>4</duration></backup>" + lower));

        Assert.Equal([62, 62, -1, -1], Notes(score).Select(note => (int)note.TrillValue).ToList());
        Assert.Equal([-1, -1, -1, -1], Notes(score, 1).Select(note => (int)note.TrillValue).ToList());
        Assert.Equal([true, true, false, false], Notes(score, 1).Select(note => note.Vibrato == VibratoType.Slight).ToList());
    }

    [Fact]
    public void ATrillAboveTheHighestFret_IsLeftOffWithASentence()
    {
        string note = Written("E", 6, Trill("whole"), technical: "<string>1</string><fret>24</fret>");
        var warnings = new List<string>();

        var score = SongProcessor.ReadScore(Song(TabStaff(), Four(note)), warnings, out _);

        Assert.False(Notes(score)[0].IsTrill);
        Assert.Contains("1 trill is left off: its second note would be above the highest fret.", warnings);
    }
}
